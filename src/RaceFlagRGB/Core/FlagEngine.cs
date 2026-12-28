using System;

namespace RaceFlagRGB.Core
{
    /// <summary>
    /// Decides which single flag to show from everything the game reports.
    /// Pure logic with no SimHub types, so it can be reused by any front end.
    /// Thread-safe: SimHub feeds it from its data thread, outputs read it from their own threads.
    /// </summary>
    public sealed class FlagEngine
    {
        private readonly object _lock = new object();
        private FlagInputs _inputs = FlagInputs.Empty;

        private bool _greenLatched;
        private bool _checkeredLatched;

        private FlagKind _testFlag = FlagKind.None;
        private DateTime _testUntilUtc = DateTime.MinValue;

        public void Update(FlagInputs inputs, DateTime nowUtc)
        {
            inputs = inputs ?? FlagInputs.Empty;
            lock (_lock)
            {
                // Green stays lit until any other flag comes out or the session ends.
                if (!inputs.InSession || AnyOtherFlag(inputs)) _greenLatched = false;
                else if (inputs.Green) _greenLatched = true;

                // Chequered stays lit until you leave the session.
                if (!inputs.InSession) _checkeredLatched = false;
                else if (inputs.Checkered) _checkeredLatched = true;

                _inputs = inputs;
            }
        }

        public void StartTest(FlagKind flag, TimeSpan duration, DateTime nowUtc)
        {
            lock (_lock)
            {
                _testFlag = flag;
                _testUntilUtc = nowUtc + duration;
            }
        }

        public void StopTest()
        {
            lock (_lock) { _testFlag = FlagKind.None; _testUntilUtc = DateTime.MinValue; }
        }

        private static bool AnyOtherFlag(FlagInputs f) =>
            f.Red || f.Black || f.Checkered || f.FullCourseCaution || f.Yellow || f.Debris ||
            f.Orange || f.Blue || f.White || f.OneLapToGreen;

        /// <summary>True while a game is running a session (not in menus or a replay).</summary>
        public bool InSession
        {
            get { lock (_lock) return _inputs.InSession; }
        }

        public FlagKind Resolve(DateTime nowUtc, out bool isTest, out string gameName)
        {
            lock (_lock)
            {
                gameName = _inputs.GameName;

                if (_testFlag != FlagKind.None && nowUtc < _testUntilUtc)
                {
                    isTest = true;
                    return _testFlag;
                }
                isTest = false;

                var f = _inputs;
                if (!f.InSession) return FlagKind.None;

                if (f.Red) return FlagKind.Red;
                if (f.Black) return FlagKind.Black;
                if (_checkeredLatched) return FlagKind.Checkered;
                if (f.FullCourseCaution) return FlagKind.FullCourseCaution;
                if (f.Yellow) return FlagKind.Yellow;
                if (f.Debris) return FlagKind.Debris;
                if (f.Orange) return FlagKind.Orange;
                if (f.Blue) return FlagKind.Blue;
                if (f.White) return FlagKind.White;
                if (f.OneLapToGreen) return FlagKind.OneLapToGreen;
                if (_greenLatched) return FlagKind.Green;
                return FlagKind.None;
            }
        }
    }
}
