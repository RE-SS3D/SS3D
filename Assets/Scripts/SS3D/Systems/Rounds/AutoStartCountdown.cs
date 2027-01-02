using System;

namespace SS3D.Systems.Rounds
{
    /// <summary>
    /// The lobby's self-starting countdown (<c>lobby.md</c> §7), one tick per second. While the round is idle and
    /// enough players are connected (lobby effort Decision 8), it counts down and then asks for a start; Ready only
    /// decides who spawns. A hold (an admin cancelling a countdown, or a failed station load) stops it until an admin
    /// starts a round; an admin's own also lapses (<see cref="UnattendedHold"/>).
    /// </summary>
    public sealed class AutoStartCountdown
    {
        /// <summary>Seconds until the start request; 0 when not counting.</summary>
        public int SecondsLeft { get; private set; }

        public bool Held { get; private set; }

        private readonly UnattendedHold _unattended = new();
        private bool _heldByAdmin;

        /// <param name="byAdmin">An admin chose this hold. Only that kind lapses: a station that can't load would fail again.</param>
        public void SetHeld(bool held, bool byAdmin = false)
        {
            Held = held;
            _heldByAdmin = held && byAdmin;
        }

        /// <summary>Advances the hold one second; true exactly when an admin's hold has been left alone too long.</summary>
        public bool HoldLapses(bool adminOnline) => _unattended.Tick(_heldByAdmin, adminOnline);

        /// <summary>Advances one second; true exactly when the round should start now.</summary>
        /// <param name="countdownSeconds">Where a fresh countdown starts (<see cref="ServerSettings.CountdownSeconds"/>).</param>
        public bool Tick(bool enabled, bool idle, int connectedCount, int minimumConnected = 1,
            int countdownSeconds = ServerSettings.DefaultCountdownSeconds)
        {
            if (!enabled || Held || !idle || connectedCount < Math.Max(1, minimumConnected))
            {
                SecondsLeft = 0;
                return false;
            }

            if (SecondsLeft == 0)
            {
                SecondsLeft = Math.Max(1, countdownSeconds);
                return false;
            }

            SecondsLeft--;
            return SecondsLeft == 0;
        }
    }
}
