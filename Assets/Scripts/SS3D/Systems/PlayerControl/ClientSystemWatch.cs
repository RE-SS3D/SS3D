using System.Collections.Generic;
using SS3D.Systems.PlayerControl.Messages;

namespace SS3D.Systems.PlayerControl
{
    /// <summary>
    /// Picks the <see cref="ClientSystemReport"/>s worth sending: the first, and each one that differs from the last sent.
    /// One must hold for <see cref="SettleSeconds"/> first, so dragging the window's edge sends one report, not one a second.
    /// </summary>
    public sealed class ClientSystemWatch
    {
        public const float SettleSeconds = 3f;

        private ClientSystemReport? _sent;
        private ClientSystemReport? _candidate;
        private float _candidateSince;

        /// <summary>Takes the current reading; true when it should be sent now.</summary>
        public bool ShouldSend(ClientSystemReport report, float now)
        {
            if (!Same(report, _candidate))
            {
                _candidate = report;
                _candidateSince = now;
            }

            if (now - _candidateSince < SettleSeconds || Same(report, _sent))
            {
                return false;
            }

            _sent = report;
            return true;
        }

        private static bool Same(ClientSystemReport report, ClientSystemReport? other) =>
            other != null && EqualityComparer<ClientSystemReport>.Default.Equals(report, other.Value);
    }
}
