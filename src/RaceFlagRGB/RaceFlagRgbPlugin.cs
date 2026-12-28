using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using GameReaderCommon;
using RaceFlagRGB.Core;
using RaceFlagRGB.Outputs;
using RaceFlagRGB.Updates;
using SimHub.Plugins;

namespace RaceFlagRGB
{
    [PluginDescription("Shows race flags on your PC's RGB lighting (SignalRGB first, more lighting apps to come).")]
    [PluginAuthor("Race Flag RGB")]
    [PluginName("Race Flag RGB")]
    public class RaceFlagRgbPlugin : IPlugin, IDataPlugin, IWPFSettingsV2
    {
        public static readonly FlagKind[] TestableFlags =
        {
            FlagKind.Green, FlagKind.Yellow, FlagKind.FullCourseCaution, FlagKind.Blue, FlagKind.White,
            FlagKind.Red, FlagKind.Black, FlagKind.Orange, FlagKind.Debris, FlagKind.Checkered, FlagKind.OneLapToGreen,
        };

        /// <summary>How long a test flag from the settings screen or a button stays on.</summary>
        public const double TestSeconds = 6;

        private readonly FlagEngine _engine = new FlagEngine();
        private readonly List<IRgbOutput> _outputs = new List<IRgbOutput>();

        public RaceFlagRgbSettings Settings { get; private set; }
        public SignalRgbOutput SignalRgb { get; private set; }
        public OpenRgbOutput OpenRgb { get; private set; }
        public UpdateChecker Updates { get; } = new UpdateChecker();
        private System.Threading.Timer _updateTimer;

        /// <summary>This plugin's DLL in SimHub's folder.</summary>
        public static string PluginDllPath => typeof(RaceFlagRgbPlugin).Assembly.Location;
        public IReadOnlyList<IRgbOutput> Outputs => _outputs;

        public PluginManager PluginManager { get; set; }

        public ImageSource PictureIcon => CheckeredIcon.Value;

        public string LeftMenuTitle => "Race Flag RGB";

        public void Init(PluginManager pluginManager)
        {
            SimHub.Logging.Current.Info("RaceFlagRGB: starting");
            Settings = this.ReadCommonSettings("GeneralSettings", () => new RaceFlagRgbSettings());
            ApplySettings();

            // Starting the SignalRGB output (re)installs the effect with the current state.
            SignalRgb = new SignalRgbOutput(CurrentState);
            _outputs.Add(SignalRgb);
            OpenRgb = new OpenRgbOutput(CurrentState, CurrentIdleLook, () => Settings.OpenRgbHost, () => Settings.OpenRgbPort);
            _outputs.Add(OpenRgb);
            StartChosenOutput();

            // Updates: tidy up after a previous update, then check a little after startup and every 12 hours.
            UpdateChecker.CleanUpAfterUpdate(PluginDllPath);
            _updateTimer = new System.Threading.Timer(_ => AutoCheckForUpdates(), null,
                TimeSpan.FromSeconds(15), TimeSpan.FromHours(12));

            // Properties other SimHub features (dashboards, LED profiles) can use.
            this.AttachDelegate("CurrentFlag", () => CurrentState().Flag.ToString());
            this.AttachDelegate("IsTest", () => CurrentState().IsTest);
            this.AttachDelegate("SignalRgbConnected", () => SignalRgb.IsConnected);
            this.AttachDelegate("OpenRgbConnected", () => OpenRgb.IsConnected);
            this.AttachDelegate("UpdateAvailable", () => Updates.UpdateAvailable);
            this.AttachDelegate("Version", () => UpdateChecker.CurrentVersion.ToString(3));

            // Actions you can map to a button box or Stream Deck in SimHub's Controls and events.
            foreach (var flag in TestableFlags)
            {
                var f = flag;
                this.AddAction("Test" + f, (a, b) => StartTest(f));
            }
            this.AddAction("StopTest", (a, b) => StopTest());
        }

        public void DataUpdate(PluginManager pluginManager, ref GameData data)
        {
            try
            {
                _engine.Update(ReadInputs(data), DateTime.UtcNow);

                if (_outputs.Count > 0)
                {
                    var state = CurrentState();
                    foreach (var o in _outputs) o.Push(state);
                }
            }
            catch (Exception ex)
            {
                // DataUpdate is on SimHub's critical path: never throw from here.
                SimHub.Logging.Current.Error("RaceFlagRGB: DataUpdate failed", ex);
            }
        }

        public void End(PluginManager pluginManager)
        {
            _updateTimer?.Dispose();
            _engine.StopTest();
            foreach (var o in _outputs) o.Stop();
            this.SaveCommonSettings("GeneralSettings", Settings);
        }

        public System.Windows.Controls.Control GetWPFSettingsControl(PluginManager pluginManager) => new SettingsControl(this);

        public LightState CurrentState()
        {
            var flag = _engine.Resolve(DateTime.UtcNow, out bool isTest, out string game);
            int brightness = Settings?.Brightness ?? 100;
            var state = flag == FlagKind.None && _engine.InSession && (Settings?.LightsOffWhileRacing ?? true)
                ? LightState.Off(brightness, game)
                : FlagStyles.For(flag, brightness, isTest, game);
            if (Settings != null)
            {
                var idle = CurrentIdleLook();
                state.IdleColor = idle.Color.ToString();
                state.IdleStyle = idle.Style;
                state.IdleSpeed = idle.Speed;
            }
            return state;
        }

        private async void AutoCheckForUpdates()
        {
            if (Settings == null || !Settings.CheckForUpdates) return;
            try
            {
                await Updates.CheckAsync();
                if (Updates.UpdateAvailable)
                    SimHub.Logging.Current.Info($"RaceFlagRGB: update available, {Updates.LatestTag}");
            }
            catch (Exception ex)
            {
                SimHub.Logging.Current.Info("RaceFlagRGB: update check failed: " + ex.Message);
            }
        }

        public void StartTest(FlagKind flag) =>
            _engine.StartTest(flag, TimeSpan.FromSeconds(TestSeconds), DateTime.UtcNow);

        public void StopTest() => _engine.StopTest();

        /// <summary>Switches which lighting app gets the flags. Only one runs at a time.</summary>
        public void SetLightingApp(string app)
        {
            if (Array.IndexOf(LightingApps.All, app) < 0) return;
            Settings.LightingApp = app;
            SaveSettings();
            StartChosenOutput();
        }

        private void StartChosenOutput()
        {
            bool open = Settings.LightingApp == LightingApps.OpenRgb;
            // Stop the other one first, so it hands the devices back cleanly.
            if (open) { SignalRgb.Stop(); OpenRgb.Start(); }
            else { OpenRgb.Stop(); SignalRgb.Start(); }
        }

        /// <summary>Reconnects with the current host and port.</summary>
        public void RestartOpenRgb()
        {
            if (Settings.LightingApp != LightingApps.OpenRgb) return;
            OpenRgb.Stop();
            OpenRgb.Start();
        }

        public IdleLook CurrentIdleLook() => new IdleLook
        {
            Color = Rgb.Parse(Settings.IdleColor),
            Style = Array.IndexOf(IdleLook.Styles, Settings.IdleStyle) >= 0 ? Settings.IdleStyle : IdleLook.Breathing,
            Speed = Math.Max(1, Math.Min(100, Settings.IdleSpeed)),
        };

        public void ApplySettings()
        {
            Settings.Brightness = Math.Max(10, Math.Min(100, Settings.Brightness));
        }

        public void SaveSettings()
        {
            ApplySettings();
            this.SaveCommonSettings("GeneralSettings", Settings);
        }

        private static FlagInputs ReadInputs(GameData data)
        {
            var d = data.NewData;
            if (!data.GameRunning || d == null || data.GameReplay)
                return new FlagInputs { InSession = false, GameName = data.GameName };

            return new FlagInputs
            {
                InSession = true,
                GameName = data.GameName,
                Green = d.Flag_Green != 0,
                OneLapToGreen = d.Flag_OneLapToGreen != 0,
                White = d.Flag_White != 0,
                Blue = d.Flag_Blue != 0,
                Orange = d.Flag_Orange != 0,
                Debris = d.Flag_Debris != 0,
                Yellow = d.Flag_Yellow != 0,
                FullCourseCaution = d.Flag_FullCourseCaution != 0,
                Checkered = d.Flag_Checkered != 0,
                Black = d.Flag_Black != 0 || d.Flag_FurledBlack != 0 || d.Flag_Disqualified != 0,
                Red = d.Flag_Red != 0,
            };
        }

        /// <summary>A small chequered-flag icon for SimHub's left menu, drawn in code.</summary>
        private static readonly Lazy<ImageSource> CheckeredIcon = new Lazy<ImageSource>(() =>
        {
            var group = new DrawingGroup();
            var white = Brushes.White;
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 4; x++)
                    if ((x + y) % 2 == 0)
                        group.Children.Add(new GeometryDrawing(white, null, new RectangleGeometry(new Rect(2 + x * 5, 2 + y * 5, 5, 5))));
            group.Children.Add(new GeometryDrawing(null, new Pen(white, 1), new RectangleGeometry(new Rect(2, 2, 20, 20))));
            var image = new DrawingImage(group);
            image.Freeze();
            return image;
        });
    }
}
