using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using RaceFlagRGB.Core;

namespace RaceFlagRGB.Outputs
{
    /// <summary>
    /// Drives SignalRGB through a custom effect, "Race Flag Lights".
    ///
    /// SignalRGB runs effects inside an HTTPS page on an old Chromium, which blocks every route to
    /// this PC (http://127.0.0.1, ws://, file://), and its control API needs SignalRGB Pro.
    /// But it reloads an effect within ~60 ms when the file changes on disk. So whenever the
    /// light state changes, this rewrites the effect file with the state built in.
    /// </summary>
    public sealed class SignalRgbOutput : IRgbOutput
    {
        public const string EffectFileName = "Race Flag Lights.html";
        private const string EffectResource = "RaceFlagRGB.Effects.SignalRGB.html";
        private const string StatePlaceholder = "{{STATE_JSON}}";

        /// <summary>Don't rewrite more often than this, so a flickering flag can't thrash SignalRGB.</summary>
        private static readonly TimeSpan MinWriteInterval = TimeSpan.FromMilliseconds(400);

        /// <summary>Every version of the effect file is padded to this size (see Write).</summary>
        private const int FixedEffectSize = 8192;

        private readonly Func<LightState> _currentState;
        private readonly string _template;
        private Timer _timer;
        private int _busy;
        private string _lastJson;
        private DateTime _lastWriteUtc = DateTime.MinValue;

        public SignalRgbOutput(Func<LightState> currentState)
        {
            _currentState = currentState;
            _template = LoadTemplate();
        }

        public string Name => "SignalRGB";

        /// <summary>SignalRGB can't report back, so "connected" means we can write its effect.</summary>
        public bool IsConnected => IsRunning && IsSignalRgbFolderPresent && LastError == null && _lastJson != null;

        public string LastError { get; private set; }

        public DateTime LastWriteUtc => _lastWriteUtc;

        public string Status
        {
            get
            {
                if (!IsRunning) return "Off";
                if (!IsSignalRgbFolderPresent) return "SignalRGB doesn't seem to be installed (no Documents\\WhirlwindFX folder).";
                if (LastError != null) return "Can't update the effect: " + LastError;
                if (_lastJson == null) return "Starting...";
                return "Sending flags. In SignalRGB, select the \"Race Flag Lights\" effect.";
            }
        }

        /// <summary>SignalRGB's custom effects folder (follows OneDrive-redirected Documents).</summary>
        public static string EffectsFolder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WhirlwindFX", "Effects");

        public static string EffectPath => Path.Combine(EffectsFolder, EffectFileName);

        public static bool IsSignalRgbFolderPresent =>
            Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WhirlwindFX"));

        public bool IsRunning => _timer != null;

        public void Start()
        {
            if (_timer != null) return;
            _lastJson = null;
            _timer = new Timer(_ => Tick(), null, 0, 50);
        }

        public void Stop()
        {
            if (_timer == null) return;
            _timer.Dispose();
            _timer = null;
            // Leave SignalRGB on the idle look when SimHub closes or you switch to another lighting app.
            Write(_currentState().AsIdle());
            _lastJson = null;
        }

        // The timer reads the state itself, so SimHub's data thread never waits on disk.
        public void Push(LightState state) { }

        /// <summary>Rewrites the effect now, e.g. from the settings screen. Returns a message for the user.</summary>
        public string InstallEffect()
        {
            if (!IsSignalRgbFolderPresent)
                return "SignalRGB doesn't seem to be installed (no Documents\\WhirlwindFX folder).";
            _lastJson = null;
            return Write(_currentState())
                ? "Effect installed. In SignalRGB, pick \"Race Flag Lights\" from your effects."
                : "Could not install the effect: " + LastError;
        }

        private void Tick()
        {
            if (Interlocked.Exchange(ref _busy, 1) == 1) return;
            try
            {
                var state = _currentState();
                string json = state.ToJson();
                if (json == _lastJson) return;
                if (DateTime.UtcNow - _lastWriteUtc < MinWriteInterval) return; // try again next tick
                Write(state);
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
            finally
            {
                Interlocked.Exchange(ref _busy, 0);
            }
        }

        private bool Write(LightState state)
        {
            if (!IsSignalRgbFolderPresent) return false;
            string json = state.ToJson();
            try
            {
                Directory.CreateDirectory(EffectsFolder);
                byte[] bytes = Encoding.UTF8.GetBytes(_template.Replace(StatePlaceholder, json));
                // Pad every version to the same size with trailing spaces (harmless after </script>).
                // Then each update is one in-place write of the whole file: no delete (which makes
                // SignalRGB drop the effect) and no truncate (an empty file SignalRGB might load).
                int size = ((bytes.Length + 1023) / 1024 + 1) * 1024;
                if (size < FixedEffectSize) size = FixedEffectSize;
                var padded = new byte[size];
                Buffer.BlockCopy(bytes, 0, padded, 0, bytes.Length);
                for (int i = bytes.Length; i < size; i++) padded[i] = (byte)' ';
                padded[size - 1] = (byte)'\n';

                using (var fs = new FileStream(EffectPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                {
                    fs.Write(padded, 0, padded.Length);
                    if (fs.Length > padded.Length) fs.SetLength(padded.Length);
                }
                _lastJson = json;
                _lastWriteUtc = DateTime.UtcNow;
                LastError = null;
                return true;
            }
            catch (Exception ex)
            {
                // SignalRGB may be reading the file at this instant; the next tick retries.
                LastError = ex.Message;
                return false;
            }
        }

        private static string LoadTemplate()
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(EffectResource))
            using (var r = new StreamReader(s))
            {
                return r.ReadToEnd();
            }
        }
    }
}
