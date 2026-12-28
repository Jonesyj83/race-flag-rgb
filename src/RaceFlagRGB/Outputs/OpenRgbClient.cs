using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;

namespace RaceFlagRGB.Outputs
{
    /// <summary>One RGB device OpenRGB controls.</summary>
    public sealed class OpenRgbDevice
    {
        public int Index;
        public string Name;
        public int LedCount;
    }

    /// <summary>
    /// Minimal client for OpenRGB's SDK server (Settings, SDK Server, Start Server; default port 6742).
    /// Speaks protocol version 0, which every OpenRGB release supports: the client never asks for a
    /// newer one, so the server answers in version 0 layouts. All values are little-endian.
    /// Spec: https://gitlab.com/CalcProgrammer1/OpenRGB/-/blob/master/Documentation/OpenRGBSDK.md
    /// </summary>
    public sealed class OpenRgbClient : IDisposable
    {
        public const int RequestControllerCount = 0;
        public const int RequestControllerData = 1;
        public const int SetClientName = 50;
        public const int DeviceListUpdated = 100;
        public const int UpdateLeds = 1050;
        public const int SetCustomMode = 1100;

        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("ORGB");

        private TcpClient _tcp;
        private NetworkStream _stream;

        /// <summary>Set when OpenRGB says its device list changed: reconnect to pick up the new list.</summary>
        public bool DeviceListChanged { get; private set; }

        public bool Connected => _tcp?.Connected ?? false;

        public void Connect(string host, int port, string clientName, int timeoutMs = 2000)
        {
            Dispose();
            var tcp = new TcpClient { NoDelay = true, ReceiveTimeout = timeoutMs, SendTimeout = timeoutMs };
            var ar = tcp.BeginConnect(host, port, null, null);
            if (!ar.AsyncWaitHandle.WaitOne(timeoutMs))
            {
                tcp.Close();
                throw new IOException($"OpenRGB isn't answering on {host}:{port}");
            }
            tcp.EndConnect(ar);
            _tcp = tcp;
            _stream = tcp.GetStream();
            DeviceListChanged = false;

            var name = Encoding.UTF8.GetBytes(clientName + "\0");
            Send(0, SetClientName, name);
        }

        public List<OpenRgbDevice> GetDevices()
        {
            Send(0, RequestControllerCount, null);
            var countData = Receive(RequestControllerCount);
            int count = (int)BitConverter.ToUInt32(countData, 0);

            var list = new List<OpenRgbDevice>();
            for (int i = 0; i < count; i++)
            {
                Send(i, RequestControllerData, null); // protocol 0: no payload
                var data = Receive(RequestControllerData);
                var dev = ParseControllerV0(data);
                dev.Index = i;
                list.Add(dev);
            }
            return list;
        }

        /// <summary>Puts a device in direct ("custom") mode so it shows the colours we send.</summary>
        public void SetDirectMode(int deviceIndex) => Send(deviceIndex, SetCustomMode, null);

        /// <summary>Sets every LED of a device. colors holds R,G,B for each LED (3 bytes per LED).</summary>
        public void SetLeds(int deviceIndex, byte[] rgb, int ledCount)
        {
            // data_size (uint32) + num_colors (uint16) + 4 bytes per colour (R, G, B, padding)
            int size = 4 + 2 + 4 * ledCount;
            var p = new byte[size];
            WriteU32(p, 0, (uint)size);
            p[4] = (byte)(ledCount & 0xFF);
            p[5] = (byte)(ledCount >> 8);
            for (int i = 0; i < ledCount; i++)
            {
                p[6 + i * 4] = rgb[i * 3];
                p[7 + i * 4] = rgb[i * 3 + 1];
                p[8 + i * 4] = rgb[i * 3 + 2];
            }
            Send(deviceIndex, UpdateLeds, p);
        }

        /// <summary>Reads and discards anything the server sent on its own (e.g. device list changes).</summary>
        public void DrainIncoming()
        {
            while (_tcp != null && _tcp.Available >= 16)
            {
                ReadHeader(out _, out int id, out int size);
                if (size > 0) ReadExactly(size);
                if (id == DeviceListUpdated) DeviceListChanged = true;
            }
        }

        public void Dispose()
        {
            try { _stream?.Dispose(); } catch { }
            try { _tcp?.Close(); } catch { }
            _stream = null;
            _tcp = null;
        }

        // ---- framing ----

        private void Send(int deviceIndex, int packetId, byte[] payload)
        {
            int len = payload?.Length ?? 0;
            var buf = new byte[16 + len];
            Buffer.BlockCopy(Magic, 0, buf, 0, 4);
            WriteU32(buf, 4, (uint)deviceIndex);
            WriteU32(buf, 8, (uint)packetId);
            WriteU32(buf, 12, (uint)len);
            if (len > 0) Buffer.BlockCopy(payload, 0, buf, 16, len);
            _stream.Write(buf, 0, buf.Length);
        }

        /// <summary>Waits for a reply with this packet id, skipping anything else the server sends.</summary>
        private byte[] Receive(int expectedId)
        {
            for (int guard = 0; guard < 64; guard++)
            {
                ReadHeader(out _, out int id, out int size);
                var data = size > 0 ? ReadExactly(size) : new byte[0];
                if (id == expectedId) return data;
                if (id == DeviceListUpdated) DeviceListChanged = true;
            }
            throw new IOException("OpenRGB sent unexpected data");
        }

        private void ReadHeader(out int deviceIndex, out int id, out int size)
        {
            var h = ReadExactly(16);
            if (h[0] != Magic[0] || h[1] != Magic[1] || h[2] != Magic[2] || h[3] != Magic[3])
                throw new IOException("Not an OpenRGB server (bad packet header)");
            deviceIndex = (int)BitConverter.ToUInt32(h, 4);
            id = (int)BitConverter.ToUInt32(h, 8);
            size = (int)BitConverter.ToUInt32(h, 12);
            if (size < 0 || size > 16 * 1024 * 1024) throw new IOException("OpenRGB packet too large");
        }

        private byte[] ReadExactly(int n)
        {
            var buf = new byte[n];
            int got = 0;
            while (got < n)
            {
                int r = _stream.Read(buf, got, n - got);
                if (r <= 0) throw new IOException("OpenRGB closed the connection");
                got += r;
            }
            return buf;
        }

        private static void WriteU32(byte[] b, int o, uint v)
        {
            b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24);
        }

        // ---- controller data, protocol 0 layout ----

        /// <summary>Reads the device name and LED count from a protocol-0 controller data block.</summary>
        public static OpenRgbDevice ParseControllerV0(byte[] d)
        {
            var r = new Reader(d);
            r.U32();                  // data_size
            r.I32();                  // type
            string name = r.Str();    // name
            r.Str();                  // description
            r.Str();                  // version
            r.Str();                  // serial
            r.Str();                  // location

            int modes = r.U16();
            r.I32();                  // active_mode
            for (int m = 0; m < modes; m++)
            {
                r.Str();              // mode name
                r.Skip(4 * 9);        // value, flags, speed_min, speed_max, colors_min, colors_max, speed, direction, color_mode
                int colors = r.U16();
                r.Skip(4 * colors);
            }

            int zones = r.U16();
            for (int z = 0; z < zones; z++)
            {
                r.Str();              // zone name
                r.Skip(4 * 4);        // type, leds_min, leds_max, leds_count
                int matrixLen = r.U16();
                r.Skip(matrixLen);    // height, width, map (matrixLen bytes in all)
            }

            int leds = r.U16();
            return new OpenRgbDevice { Name = name, LedCount = leds };
        }

        private sealed class Reader
        {
            private readonly byte[] _d;
            private int _p;
            public Reader(byte[] d) { _d = d; }

            private void Need(int n)
            {
                if (_p + n > _d.Length) throw new IOException("OpenRGB device data is shorter than expected");
            }

            public uint U32() { Need(4); var v = BitConverter.ToUInt32(_d, _p); _p += 4; return v; }
            public int I32() { Need(4); var v = BitConverter.ToInt32(_d, _p); _p += 4; return v; }
            public int U16() { Need(2); var v = BitConverter.ToUInt16(_d, _p); _p += 2; return v; }
            public void Skip(int n) { Need(n); _p += n; }

            public string Str()
            {
                int len = U16();
                Need(len);
                var s = Encoding.UTF8.GetString(_d, _p, Math.Max(0, len - 1)); // len includes the null
                _p += len;
                return s;
            }
        }
    }
}
