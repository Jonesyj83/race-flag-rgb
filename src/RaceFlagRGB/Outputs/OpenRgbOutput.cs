using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using RaceFlagRGB.Core;

namespace RaceFlagRGB.Outputs
{
    /// <summary>
    /// Drives every device OpenRGB controls, through OpenRGB's SDK server.
    /// OpenRGB has no effect engine, so this animates the flags itself (about 30 frames a second),
    /// using the same LightRenderer maths as the SignalRGB effect.
    /// Don't let SignalRGB and OpenRGB control the same devices at once: they'd fight.
    /// </summary>
    public sealed class OpenRgbOutput : IRgbOutput
    {
        private const int FrameMs = 33;
        private static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(5);
        /// <summary>Re-send a still look this often, in case another app changed the colours.</summary>
        private static readonly TimeSpan StillRefresh = TimeSpan.FromSeconds(1);

        private readonly Func<LightState> _currentState;
        private readonly Func<IdleLook> _idle;
        private readonly Func<string> _host;
        private readonly Func<int> _port;

        private Thread _thread;
        private volatile bool _running;
        private volatile string _status = "Off";
        private volatile bool _connected;

        public OpenRgbOutput(Func<LightState> currentState, Func<IdleLook> idle, Func<string> host, Func<int> port)
        {
            _currentState = currentState;
            _idle = idle;
            _host = host;
            _port = port;
        }

        public string Name => "OpenRGB";
        public string Status => _status;
        public bool IsConnected => _connected;
        public bool IsRunning => _running;
        public IReadOnlyList<OpenRgbDevice> Devices { get; private set; } = new List<OpenRgbDevice>();

        public void Start()
        {
            if (_running) return;
            _running = true;
            _status = "Connecting...";
            _thread = new Thread(Run) { IsBackground = true, Name = "RaceFlagRGB OpenRGB" };
            _thread.Start();
        }

        public void Stop()
        {
            if (!_running) return;
            _running = false;
            _thread?.Join(3000);
            _thread = null;
            _connected = false;
            _status = "Off";
        }

        public void Push(LightState state) { } // the render thread reads the state itself

        private void Run()
        {
            while (_running)
            {
                string host = _host() ?? "127.0.0.1";
                int port = _port();
                using (var client = new OpenRgbClient())
                {
                    try
                    {
                        _status = $"Connecting to OpenRGB on {host}:{port}...";
                        client.Connect(host, port, "Race Flag RGB");
                        var devices = client.GetDevices().Where(d => d.LedCount > 0).ToList();
                        foreach (var d in devices) client.SetDirectMode(d.Index);
                        Devices = devices;
                        _connected = true;
                        _status = devices.Count == 0
                            ? "Connected, but OpenRGB has no devices with LEDs"
                            : $"Connected: {devices.Count} device(s), {devices.Sum(d => d.LedCount)} LEDs";

                        RenderLoop(client, devices);
                    }
                    catch (Exception ex)
                    {
                        _status = _running
                            ? $"Not connected: {ex.Message}. In OpenRGB, open Settings, SDK Server and click Start Server. Retrying..."
                            : "Off";
                    }
                    finally
                    {
                        if (_connected && !_running) TryShowIdle(client);
                        _connected = false;
                    }
                }
                Sleep(ReconnectDelay);
            }
        }

        private void RenderLoop(OpenRgbClient client, List<OpenRgbDevice> devices)
        {
            var clock = Stopwatch.StartNew();
            string lastKey = null;
            double lookStart = 0;
            string lastSent = null;
            var lastSendAt = TimeSpan.MinValue;
            var buffers = devices.ToDictionary(d => d.Index, d => new byte[d.LedCount * 3]);

            while (_running)
            {
                client.DrainIncoming();
                if (client.DeviceListChanged) return; // reconnect to pick up the new device list

                var state = _currentState();
                var idle = _idle();
                double now = clock.Elapsed.TotalSeconds;
                string key = state.Mode + "|" + state.Color1 + "|" + state.Color2 + "|" + state.Hz + "|" + state.Brightness;
                if (key != lastKey) { lastKey = key; lookStart = now; }

                bool animated = LightRenderer.IsAnimated(state, idle);
                string stillKey = animated ? null : key + "|" + idle.Color + "|" + idle.Style;
                bool due = animated || stillKey != lastSent || clock.Elapsed - lastSendAt > StillRefresh;

                if (due)
                {
                    double t = now - lookStart;
                    foreach (var d in devices)
                    {
                        var buf = buffers[d.Index];
                        for (int i = 0; i < d.LedCount; i++)
                        {
                            var c = LightRenderer.ColorAt(state, idle, state.Mode == "idle" ? now : t, i, d.LedCount);
                            buf[i * 3] = c.R; buf[i * 3 + 1] = c.G; buf[i * 3 + 2] = c.B;
                        }
                        client.SetLeds(d.Index, buf, d.LedCount);
                    }
                    lastSent = stillKey;
                    lastSendAt = clock.Elapsed;
                }

                Thread.Sleep(FrameMs);
            }
        }

        /// <summary>When the output is switched off or SimHub closes, leave the devices on the idle colour.</summary>
        private void TryShowIdle(OpenRgbClient client)
        {
            try
            {
                var idle = _idle();
                foreach (var d in Devices)
                {
                    var buf = new byte[d.LedCount * 3];
                    for (int i = 0; i < d.LedCount; i++)
                    {
                        var c = idle.Resting;
                        buf[i * 3] = c.R; buf[i * 3 + 1] = c.G; buf[i * 3 + 2] = c.B;
                    }
                    client.SetLeds(d.Index, buf, d.LedCount);
                }
            }
            catch { /* OpenRGB already gone */ }
        }

        private void Sleep(TimeSpan t)
        {
            var until = DateTime.UtcNow + t;
            while (_running && DateTime.UtcNow < until) Thread.Sleep(100);
        }
    }
}
