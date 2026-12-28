using System;
using System.Globalization;

namespace RaceFlagRGB.Core
{
    /// <summary>An RGB colour, 0-255 per channel.</summary>
    public struct Rgb
    {
        public byte R, G, B;

        public Rgb(double r, double g, double b)
        {
            R = Clamp(r); G = Clamp(g); B = Clamp(b);
        }

        public static readonly Rgb Black = new Rgb(0, 0, 0);

        public static Rgb Parse(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return Black;
            hex = hex.Trim().TrimStart('#');
            if (hex.Length != 6 || !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v))
                return Black;
            return new Rgb((v >> 16) & 0xFF, (v >> 8) & 0xFF, v & 0xFF);
        }

        public Rgb Scale(double k) => new Rgb(R * k, G * k, B * k);

        public static Rgb Mix(Rgb a, Rgb b, double t) =>
            new Rgb(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);

        private static byte Clamp(double v) => (byte)Math.Max(0, Math.Min(255, Math.Round(v)));

        public override string ToString() => $"#{R:X2}{G:X2}{B:X2}";
    }

    /// <summary>How the lights look with no flag. One setting for every lighting app.</summary>
    public sealed class IdleLook
    {
        public const string Solid = "Solid";
        public const string Breathing = "Breathing";
        public const string Off = "Off";
        public static readonly string[] Styles = { Breathing, Solid, Off };

        public Rgb Color = Rgb.Parse("#00BBFF");
        /// <summary>Solid, Breathing or Off.</summary>
        public string Style = Breathing;
        /// <summary>Breathing speed, 1 to 100.</summary>
        public double Speed = 30;

        /// <summary>The colour to leave on when nothing is animating any more (e.g. SimHub closing).</summary>
        public Rgb Resting => Style == Off ? Rgb.Black : Color;
    }

    /// <summary>
    /// Turns a LightState into a colour for one LED at a moment in time. Matches the drawing in the
    /// SignalRGB effect, so every output looks the same. "Left/right" and "squares" map to LED order.
    /// </summary>
    public static class LightRenderer
    {
        /// <param name="seconds">Seconds since this look started (restarts animations cleanly).</param>
        /// <param name="index">LED index within its device.</param>
        /// <param name="count">Number of LEDs in the device.</param>
        public static Rgb ColorAt(LightState s, IdleLook idle, double seconds, int index, int count)
        {
            if (s == null || s.Mode == "idle") return Idle(idle, seconds);
            if (s.Mode == "off") return Rgb.Black;

            double k = Math.Max(0.1, Math.Min(1, s.Brightness / 100.0));
            var c1 = Rgb.Parse(s.Color1).Scale(k);
            var c2 = Rgb.Parse(s.Color2).Scale(k);
            double hz = s.Hz > 0 ? s.Hz : 1;
            double phase = (seconds * hz) % 1;

            switch (s.Mode)
            {
                case "solid":
                    return c1;
                case "flash":
                    return phase < 0.5 ? c1 : c2;
                case "pulse":
                    return Rgb.Mix(c2, c1, Math.Sin(seconds * Math.PI * 2 * hz) * 0.5 + 0.5);
                case "alternate":
                {
                    bool firstHalf = index < Math.Max(1, count) / 2.0;
                    bool on = phase < 0.5;
                    return firstHalf == on ? c1 : c2;
                }
                case "checker":
                {
                    // Blocks of 2 LEDs, alternating, moving along the strip.
                    long step = (long)Math.Floor(seconds * hz * 2);
                    bool even = ((index / 2) + step) % 2 == 0;
                    return even ? c1 : c2;
                }
                default:
                    return Idle(idle, seconds);
            }
        }

        public static Rgb Idle(IdleLook idle, double seconds)
        {
            idle = idle ?? new IdleLook();
            if (idle.Style == IdleLook.Off) return Rgb.Black;
            if (idle.Style != IdleLook.Breathing) return idle.Color;
            double k = 0.25 + 0.75 * (Math.Sin(seconds * Math.PI * 2 * (idle.Speed / 100.0)) * 0.5 + 0.5);
            return idle.Color.Scale(k);
        }

        /// <summary>Whether this look changes over time (if not, outputs can send it less often).</summary>
        public static bool IsAnimated(LightState s, IdleLook idle) =>
            s == null || s.Mode == "idle" ? (idle?.Style ?? IdleLook.Breathing) == IdleLook.Breathing
                                          : s.Mode != "solid" && s.Mode != "off";
    }
}
