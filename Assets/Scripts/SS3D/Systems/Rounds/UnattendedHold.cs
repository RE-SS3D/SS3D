using System.Linq;
using SS3D.Core;
using SS3D.Systems.PlayerControl;

namespace SS3D.Systems.Rounds
{
    /// <summary>
    /// Lets go of an admin's hold (the lobby countdown, the round-end summary) once no admin has been online for
    /// <see cref="Seconds"/>, so a server isn't left paused with nobody there to resume it. One <see cref="Tick"/> per second.
    /// </summary>
    public sealed class UnattendedHold
    {
        public const int Seconds = 300;

        /// <summary>Why a hold lapsed, for the log and Admin chat.</summary>
        public static readonly string Reason = $"no admin online for {Seconds / 60} minutes";

        private int _secondsAlone;

        /// <summary>Advances one second; true exactly when the hold should be let go. An admin coming back starts the wait over.</summary>
        public bool Tick(bool heldByAdmin, bool adminOnline)
        {
            if (!heldByAdmin || adminOnline)
            {
                _secondsAlone = 0;
                return false;
            }

            _secondsAlone++;
            if (_secondsAlone < Seconds)
                return false;

            _secondsAlone = 0;
            return true;
        }

        /// <summary>Server: someone who could resume a hold is connected.</summary>
        internal static bool IsAdminOnline() =>
            SubSystems.TryGet(out PlayerSubSystem players)
            && players.OnlinePlayers.Any(player => player != null && ServerSettingsService.IsAdministrator(player.Owner));
    }
}
