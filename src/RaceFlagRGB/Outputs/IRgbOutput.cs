using RaceFlagRGB.Core;

namespace RaceFlagRGB.Outputs
{
    /// <summary>
    /// A lighting system the plugin can drive. SignalRGB is the first; OpenRGB, WLED,
    /// Hue and others can be added later by implementing this.
    /// </summary>
    public interface IRgbOutput
    {
        string Name { get; }

        /// <summary>Short status for the settings screen, e.g. "Connected" or "Waiting for SignalRGB".</summary>
        string Status { get; }

        bool IsConnected { get; }

        void Start();

        void Stop();

        /// <summary>Called whenever the wanted look may have changed (about 60 times a second).</summary>
        void Push(LightState state);
    }
}
