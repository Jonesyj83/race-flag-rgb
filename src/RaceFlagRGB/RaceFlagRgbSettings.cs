namespace RaceFlagRGB
{
    /// <summary>Saved by SimHub as JSON. Keep fields public with defaults.</summary>
    public static class LightingApps
    {
        public const string SignalRgb = "SignalRGB";
        public const string OpenRgb = "OpenRGB";
        public static readonly string[] All = { SignalRgb, OpenRgb };
    }

    public class RaceFlagRgbSettings
    {
        /// <summary>Overall flag brightness, 10 to 100.</summary>
        public int Brightness = 100;

        /// <summary>Lights off while racing with no flag out. Otherwise the idle colour shows.</summary>
        public bool LightsOffWhileRacing = true;

        /// <summary>Check GitHub for a newer version when SimHub starts and every 12 hours.</summary>
        public bool CheckForUpdates = true;

        // ---- Idle look (no flag, outside a race), shared by every lighting app ----
        public string IdleColor = "#00BBFF";
        /// <summary>Solid, Breathing or Off.</summary>
        public string IdleStyle = "Breathing";
        /// <summary>Breathing speed, 1 to 100.</summary>
        public int IdleSpeed = 30;

        /// <summary>Which lighting app gets the flags: "SignalRGB" or "OpenRGB". Only one at a time,
        /// so two apps never fight over the same devices.</summary>
        public string LightingApp = LightingApps.SignalRgb;

        // ---- OpenRGB ----
        public string OpenRgbHost = "127.0.0.1";
        public int OpenRgbPort = 6742;

    }
}
