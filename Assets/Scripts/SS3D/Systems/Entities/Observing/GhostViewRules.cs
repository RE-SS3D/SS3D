using UnityEngine;

namespace SS3D.Systems.Entities.Observing
{
    /// <summary>
    /// Rules for a ghost opening a machine's screen (<c>observer.md</c> §3). /tg/ <c>tgui/states.dm</c>: a ghost gets
    /// <c>UI_UPDATE</c> (it sees the screen and its updates, and can press nothing) while the machine is within its view,
    /// and an admin ghost with AI Interact on gets <c>UI_INTERACTIVE</c>.
    /// </summary>
    public static class GhostViewRules
    {
        /// <summary>
        /// How far a ghost may be from a machine and keep its screen: /tg/'s <c>get_dist &lt; max(view size)</c>, 15 tiles
        /// at the default view, a tile being a metre here.
        /// </summary>
        public const float ViewRangeMetres = 15f;

        /// <summary>Open and range requests a client may send in a second; the rest are dropped.</summary>
        public const int MaxRequestsPerSecond = 4;

        public static bool InViewRange(Vector3 ghost, Vector3 machine) => (machine - ghost).sqrMagnitude < ViewRangeMetres * ViewRangeMetres;

        /// <summary>
        /// Whether the screen opens interactive: the ghost has Admin Interact on and the server still counts its player as
        /// an administrator. Everyone else gets it read-only.
        /// </summary>
        public static bool OpensInteractive(bool adminInteractOn, bool isAdministrator) => adminInteractOn && isAdministrator;
    }
}
