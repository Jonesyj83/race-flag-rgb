using System;
using System.Globalization;
using System.Text;

namespace RaceFlagRGB.Core
{
    /// <summary>How the lights should look. Every output (SignalRGB, OpenRGB, ...) renders this.</summary>
    public sealed class LightState
    {
        /// <summary>idle, off, solid, flash, pulse, alternate, checker</summary>
        public string Mode = "idle";
        public string Color1 = "#000000";
        public string Color2 = "#000000";
        /// <summary>Cycles per second for flash, pulse, alternate and checker.</summary>
        public double Hz;
        /// <summary>0 to 100.</summary>
        public int Brightness = 100;
        public FlagKind Flag = FlagKind.None;
        public bool IsTest;
        public string GameName;

        /// <summary>The idle look, sent along with every state so effects (SignalRGB) can draw it.</summary>
        public string IdleColor = "#00BBFF";
        public string IdleStyle = "Breathing";
        public double IdleSpeed = 30;

        /// <summary>A copy of this state showing the idle look (same idle settings and brightness).</summary>
        public LightState AsIdle() => new LightState
        {
            Mode = "idle", Brightness = Brightness, GameName = GameName,
            IdleColor = IdleColor, IdleStyle = IdleStyle, IdleSpeed = IdleSpeed,
        };

        public static LightState Idle(int brightness, string game) =>
            new LightState { Mode = "idle", Brightness = brightness, GameName = game };

        /// <summary>All lights off: used while racing with no flag out, so the case doesn't distract.</summary>
        public static LightState Off(int brightness, string game) =>
            new LightState { Mode = "off", Brightness = brightness, GameName = game };

        public string ToJson()
        {
            var sb = new StringBuilder(220);
            sb.Append('{');
            Prop(sb, "v", "1", raw: true).Append(',');
            Prop(sb, "flag", Flag.ToString()).Append(',');
            Prop(sb, "mode", Mode).Append(',');
            Prop(sb, "c1", Color1).Append(',');
            Prop(sb, "c2", Color2).Append(',');
            Prop(sb, "hz", Hz.ToString("0.###", CultureInfo.InvariantCulture), raw: true).Append(',');
            Prop(sb, "brightness", Brightness.ToString(CultureInfo.InvariantCulture), raw: true).Append(',');
            Prop(sb, "test", IsTest ? "true" : "false", raw: true).Append(',');
            Prop(sb, "game", GameName ?? "").Append(',');
            Prop(sb, "idleColor", IdleColor ?? "#000000").Append(',');
            Prop(sb, "idleStyle", IdleStyle ?? "Solid").Append(',');
            Prop(sb, "idleSpeed", IdleSpeed.ToString("0.###", CultureInfo.InvariantCulture), raw: true);
            sb.Append('}');
            return sb.ToString();
        }

        private static StringBuilder Prop(StringBuilder sb, string name, string value, bool raw = false)
        {
            sb.Append('"').Append(name).Append("\":");
            if (raw) return sb.Append(value);
            sb.Append('"');
            foreach (var ch in value)
            {
                if (ch == '"' || ch == '\\') sb.Append('\\').Append(ch);
                else if (ch < 0x20) sb.Append("\\u").Append(((int)ch).ToString("x4"));
                else sb.Append(ch);
            }
            return sb.Append('"');
        }
    }

    /// <summary>The default look for each flag.</summary>
    public static class FlagStyles
    {
        public static LightState For(FlagKind flag, int brightness, bool isTest, string game)
        {
            LightState s;
            switch (flag)
            {
                case FlagKind.Green:             s = Make("solid", "#00FF00", "#000000", 0); break;
                case FlagKind.OneLapToGreen:     s = Make("pulse", "#00FF00", "#000000", 0.8); break;
                case FlagKind.White:             s = Make("solid", "#FFFFFF", "#000000", 0); break;
                case FlagKind.Blue:              s = Make("pulse", "#0050FF", "#000010", 1.5); break;
                case FlagKind.Orange:            s = Make("pulse", "#FF6A00", "#000000", 1.0); break;
                case FlagKind.Debris:            s = Make("alternate", "#FFD000", "#FF0000", 2.0); break;
                case FlagKind.Yellow:            s = Make("flash", "#FFD000", "#000000", 2.0); break;
                case FlagKind.FullCourseCaution: s = Make("flash", "#FFD000", "#000000", 1.0); break;
                case FlagKind.Checkered:         s = Make("checker", "#FFFFFF", "#000000", 1.0); break;
                case FlagKind.Black:             s = Make("pulse", "#FFFFFF", "#000000", 0.5); break; // dark, slow white pulse
                case FlagKind.Red:               s = Make("flash", "#FF0000", "#200000", 1.0); break;
                default:                         return LightState.Idle(brightness, game);
            }
            s.Flag = flag;
            s.Brightness = brightness;
            s.IsTest = isTest;
            s.GameName = game;
            return s;
        }

        private static LightState Make(string mode, string c1, string c2, double hz) =>
            new LightState { Mode = mode, Color1 = c1, Color2 = c2, Hz = hz };
    }
}
