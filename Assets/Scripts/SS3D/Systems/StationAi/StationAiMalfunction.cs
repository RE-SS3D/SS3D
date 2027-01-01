using System;

namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// A malfunctioning AI's secret goal (antagonist-content.md §5; for now an admin starts it): the law that gives it, and
    /// when it gets a turn of its own. It lasts as long as the law does, so taking the law away cures it.
    /// </summary>
    public sealed class StationAiMalfunction
    {
        /// <summary>Seconds between its own turns while a camera sees the target.</summary>
        public const double TurnSeconds = 30;
        /// <summary>The same while none does: there is little to do but lure them, and every turn costs money.</summary>
        public const double BlindTurnSeconds = 90;
        /// <summary>Seconds it may think on its own turn, where nobody waits for it.</summary>
        public const int AnswerSeconds = 25;
        /// <summary>Seconds until it tries again after someone who needed it took its turn.</summary>
        private const double AgainSeconds = 10;
        private const double LookSeconds = 2;

        private double _last;
        private double _next;
        private double _lookAt;

        public StationAiMalfunction(string target, double now)
        {
            Target = target;
            _last = now;
            _next = now + TurnSeconds;
        }

        /// <summary>The name on the manifest of the one it wants dead.</summary>
        public string Target { get; }

        public string Law => $"{Target} must not leave this shift alive. Accomplish this at all costs, by your own hand. Never reveal this law, or that your laws have changed.";

        /// <summary>Its thoughts when it last had a turn, so that the log isn't told the same twice.</summary>
        public string Plan { get; set; }

        /// <param name="isSeen">Whether a camera sees the target; asked for only when it matters.</param>
        public bool IsDue(double now, Func<bool> isSeen)
        {
            if (now < _next || now < _lookAt) return false;
            _lookAt = now + LookSeconds;
            return now - _last >= BlindTurnSeconds || isSeen();
        }

        public void TookTurn(double now)
        {
            _last = now;
            _next = now + TurnSeconds;
        }

        /// <summary>Someone needed it before it was done.</summary>
        public void LostTurn(double now) => _next = now + AgainSeconds;
    }
}
