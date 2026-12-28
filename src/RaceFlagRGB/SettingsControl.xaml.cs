using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using RaceFlagRGB.Core;
using SimHub.Plugins.Styles;

namespace RaceFlagRGB
{
    public partial class SettingsControl : UserControl
    {
        private readonly RaceFlagRgbPlugin _plugin;
        private readonly DispatcherTimer _timer;
        private bool _loading;

        public SettingsControl()
        {
            InitializeComponent();
        }

        public SettingsControl(RaceFlagRgbPlugin plugin) : this()
        {
            _plugin = plugin;

            foreach (var flag in RaceFlagRgbPlugin.TestableFlags)
            {
                var f = flag;
                var button = new SHButtonSecondary
                {
                    Content = FriendlyName(f),
                    Margin = new Thickness(0, 0, 6, 6),
                    BorderBrush = new SolidColorBrush(SwatchColor(f)),
                    BorderThickness = new Thickness(0, 0, 0, 3),
                };
                button.Click += (s, e) => _plugin.StartTest(f);
                TestButtons.Children.Add(button);
            }

            _loading = true;
            BrightnessSlider.Value = _plugin.Settings.Brightness;
            LightsOffCheck.IsChecked = _plugin.Settings.LightsOffWhileRacing;
            AutoUpdateCheck.IsChecked = _plugin.Settings.CheckForUpdates;
            VersionText.Text = "Installed version: v" + RaceFlagRGB.Updates.UpdateChecker.CurrentVersion.ToString(3);
            foreach (var app in LightingApps.All) LightingAppCombo.Items.Add(app);
            LightingAppCombo.SelectedItem = Array.IndexOf(LightingApps.All, _plugin.Settings.LightingApp) >= 0
                ? _plugin.Settings.LightingApp : LightingApps.SignalRgb;
            ShowSectionFor((string)LightingAppCombo.SelectedItem);
            OpenRgbHostBox.Text = _plugin.Settings.OpenRgbHost;
            OpenRgbPortBox.Text = _plugin.Settings.OpenRgbPort.ToString();
            var idle = _plugin.CurrentIdleLook();
            IdleColorBox.Text = idle.Color.ToString();
            foreach (var st in IdleLook.Styles) IdleStyleCombo.Items.Add(st);
            IdleStyleCombo.SelectedItem = idle.Style;
            IdleSpeedSlider.Value = idle.Speed;
            foreach (var hex in IdlePresetColors)
            {
                var h = hex;
                var b = new Button
                {
                    Width = 20, Height = 20, Margin = new Thickness(0, 0, 4, 0), ToolTip = h, Cursor = System.Windows.Input.Cursors.Hand,
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(h)), BorderBrush = Brushes.Gray,
                };
                b.Click += (s, e) => { IdleColorBox.Text = h; SaveIdleColor(); };
                IdlePresets.Children.Add(b);
            }
            UpdateSwatch();
            _loading = false;
            UpdateLabels();

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _timer.Tick += (s, e) => RefreshStatus();
            Loaded += (s, e) => { RefreshStatus(); _timer.Start(); };
            Unloaded += (s, e) => _timer.Stop();
        }

        private void RefreshStatus()
        {
            if (_plugin == null) return;
            var state = _plugin.CurrentState();
            string flag = state.Flag != FlagKind.None ? FriendlyName(state.Flag) + " flag"
                : state.Mode == "off" ? "No flag (lights off while racing)" : "No flag (idle lighting)";
            if (state.IsTest) flag += "  (test)";
            CurrentFlagText.Text = flag;
            OutputStatusText.Text = _plugin.Settings.LightingApp == LightingApps.OpenRgb
                ? _plugin.OpenRgb?.Status ?? "" : _plugin.SignalRgb?.Status ?? "";
            OpenRgbStatusText.Text = _plugin.OpenRgb == null ? "" : "Status: " + _plugin.OpenRgb.Status;
            RefreshUpdateInfo();
        }

        private void StopTest_Click(object sender, RoutedEventArgs e) => _plugin?.StopTest();

        private void InstallEffect_Click(object sender, RoutedEventArgs e)
        {
            if (_plugin?.SignalRgb == null) return;
            InstallResultText.Text = _plugin.SignalRgb.InstallEffect();
        }

        private void Setting_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_loading || _plugin == null || BrightnessLabel == null) return;
            _plugin.Settings.Brightness = (int)BrightnessSlider.Value;
            _plugin.SaveSettings();
            UpdateLabels();
        }

        private void LightingApp_Changed(object sender, SelectionChangedEventArgs e)
        {
            var app = LightingAppCombo.SelectedItem as string;
            ShowSectionFor(app);
            if (_loading || _plugin == null || app == null) return;
            if (app == LightingApps.OpenRgb) SaveOpenRgbFields();
            _plugin.SetLightingApp(app);
        }

        private void ShowSectionFor(string app)
        {
            bool open = app == LightingApps.OpenRgb;
            SignalRgbSection.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
            OpenRgbSection.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OpenRgbApply_Click(object sender, RoutedEventArgs e)
        {
            if (_plugin == null) return;
            SaveOpenRgbFields();
            _plugin.SaveSettings();
            _plugin.RestartOpenRgb();
        }

        private void SaveOpenRgbFields()
        {
            var s = _plugin.Settings;
            if (!string.IsNullOrWhiteSpace(OpenRgbHostBox.Text)) s.OpenRgbHost = OpenRgbHostBox.Text.Trim();
            if (int.TryParse(OpenRgbPortBox.Text.Trim(), out int port) && port > 0 && port < 65536) s.OpenRgbPort = port;
            OpenRgbPortBox.Text = s.OpenRgbPort.ToString();
        }

        private static readonly string[] IdlePresetColors =
            { "#00BBFF", "#FFFFFF", "#FF0000", "#FF6A00", "#00FF00", "#8000FF", "#FF00AA" };

        private void IdleColorBox_Commit(object sender, RoutedEventArgs e) => SaveIdleColor();

        private void IdleColorBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Enter) SaveIdleColor();
        }

        private void SaveIdleColor()
        {
            if (_loading || _plugin == null) return;
            var hex = IdleColorBox.Text.Trim();
            if (!hex.StartsWith("#")) hex = "#" + hex;
            if (System.Text.RegularExpressions.Regex.IsMatch(hex, "^#[0-9A-Fa-f]{6}$"))
            {
                _plugin.Settings.IdleColor = hex.ToUpperInvariant();
                _plugin.SaveSettings();
            }
            IdleColorBox.Text = _plugin.Settings.IdleColor;
            UpdateSwatch();
        }

        private void IdleStyle_Changed(object sender, SelectionChangedEventArgs e)
        {
            UpdateLabels();
            if (_loading || _plugin == null || !(IdleStyleCombo.SelectedItem is string st)) return;
            _plugin.Settings.IdleStyle = st;
            _plugin.SaveSettings();
        }

        private void IdleSpeed_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            UpdateLabels();
            if (_loading || _plugin == null) return;
            _plugin.Settings.IdleSpeed = (int)IdleSpeedSlider.Value;
            _plugin.SaveSettings();
        }

        private void UpdateSwatch()
        {
            try { IdleSwatch.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(_plugin.Settings.IdleColor)); }
            catch { IdleSwatch.Background = Brushes.Transparent; }
        }

        private void RefreshUpdateInfo()
        {
            var u = _plugin.Updates;
            var when = u.LastCheckedUtc.HasValue ? $"  (checked {u.LastCheckedUtc.Value.ToLocalTime():HH:mm})" : "";
            UpdateStatusText.Text = u.Status + when;

            bool show = u.UpdateAvailable;
            UpdateBanner.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show) return;
            UpdateBannerTitle.Text = u.InstalledPendingRestart
                ? $"Race Flag RGB {u.LatestTag} is installed. Restart SimHub to start using it."
                : $"Race Flag RGB {u.LatestTag} is available (you have v{RaceFlagRGB.Updates.UpdateChecker.CurrentVersion.ToString(3)}).";
            UpdateBannerNotes.Text = u.InstalledPendingRestart ? "" : (u.ReleaseNotes ?? "");
            UpdateBannerNotes.Visibility = string.IsNullOrEmpty(UpdateBannerNotes.Text) ? Visibility.Collapsed : Visibility.Visible;
            InstallUpdateButton.Visibility = u.CanInstall ? Visibility.Visible : Visibility.Collapsed;
            InstallUpdateButton.IsEnabled = !u.IsInstalling;
            InstallUpdateButton.Content = u.IsInstalling ? "Installing..." : "Install update";
        }

        private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
        {
            if (_plugin == null) return;
            await _plugin.Updates.CheckAsync();
            RefreshUpdateInfo();
        }

        private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
        {
            if (_plugin == null) return;
            var msg = await _plugin.Updates.InstallAsync(RaceFlagRgbPlugin.PluginDllPath);
            RefreshUpdateInfo();
            SimHub.Logging.Current.Info("RaceFlagRGB: " + msg);
        }

        private void BuyMeABeer_Click(object sender, RoutedEventArgs e)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://buymeacoffee.com/jonesy") { UseShellExecute = true }); }
            catch { }
        }

        private void OpenReleasePage_Click(object sender, RoutedEventArgs e)
        {
            var url = _plugin?.Updates.ReleaseUrl ?? RaceFlagRGB.Updates.UpdateChecker.ReleasesPage;
            // Only ever open this project's GitHub pages.
            if (!url.StartsWith("https://github.com/" + RaceFlagRGB.Updates.UpdateChecker.Owner + "/", StringComparison.OrdinalIgnoreCase))
                url = RaceFlagRGB.Updates.UpdateChecker.ReleasesPage;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
            catch { }
        }

        private void Check_Changed(object sender, RoutedEventArgs e)
        {
            if (_loading || _plugin == null || LightsOffCheck == null) return;
            _plugin.Settings.LightsOffWhileRacing = LightsOffCheck.IsChecked == true;
            _plugin.Settings.CheckForUpdates = AutoUpdateCheck.IsChecked == true;
            _plugin.SaveSettings();
            UpdateLabels();
        }

        private void UpdateLabels()
        {
            if (BrightnessLabel == null || BrightnessSlider == null) return;
            BrightnessLabel.Text = $"Flag brightness: {BrightnessSlider.Value:0}%";
            if (IdleSpeedLabel != null && IdleSpeedSlider != null && IdleStyleCombo != null)
            {
                IdleSpeedLabel.Text = $"Breathing speed: {IdleSpeedSlider.Value:0}";
                bool breathing = (IdleStyleCombo.SelectedItem as string) == IdleLook.Breathing;
                IdleSpeedLabel.IsEnabled = IdleSpeedSlider.IsEnabled = breathing;
            }
        }

        public static string FriendlyName(FlagKind f)
        {
            switch (f)
            {
                case FlagKind.FullCourseCaution: return "Full course yellow";
                case FlagKind.OneLapToGreen: return "One lap to green";
                case FlagKind.Checkered: return "Chequered";
                case FlagKind.Orange: return "Meatball (orange)";
                case FlagKind.Debris: return "Debris";
                default: return f.ToString();
            }
        }

        private static Color SwatchColor(FlagKind f)
        {
            var hex = FlagStyles.For(f, 100, false, null).Color1;
            try { return (Color)ColorConverter.ConvertFromString(hex); }
            catch { return Colors.Gray; }
        }
    }
}
