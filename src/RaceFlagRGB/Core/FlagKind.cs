namespace RaceFlagRGB.Core
{
    /// <summary>The flags the plugin can show, from least to most important.</summary>
    public enum FlagKind
    {
        None,
        Green,
        OneLapToGreen,
        White,
        Blue,
        Orange,
        Debris,
        Yellow,
        FullCourseCaution,
        Checkered,
        Black,
        Red,
    }

    /// <summary>A snapshot of the flags the game is reporting right now.</summary>
    public sealed class FlagInputs
    {
        public static readonly FlagInputs Empty = new FlagInputs();

        public bool InSession;
        public string GameName;

        public bool Green;
        public bool OneLapToGreen;
        public bool White;
        public bool Blue;
        public bool Orange;
        public bool Debris;
        public bool Yellow;
        public bool FullCourseCaution;
        public bool Checkered;
        public bool Black;
        public bool Red;
    }
}
