using FishNet.Connection;

namespace SS3D.Systems.Entities.Observing
{
    /// <summary>
    /// Something a ghost can open from afar by clicking it (<c>observer.md</c> §3, /tg/ <c>/obj/attack_ghost</c> →
    /// <c>ui_interact</c>): a machine's screen, shown to the ghost read-only unless an admin ghost has Admin Interact
    /// on. Implemented by the machine interface; <see cref="GhostMachineViewer"/> on the ghost finds it and asks.
    /// </summary>
    public interface IGhostViewable
    {
        /// <summary>
        /// Whether a ghost may open it at all. A handheld's screen (a health scanner) or a panel only a hand on its
        /// wires can work (a wire panel) is not a machine's own screen, so ghosts don't get it.
        /// </summary>
        bool GhostsMayView { get; }

        /// <summary>
        /// Server: opens the screen for the ghost's <paramref name="conn"/>, which may only look unless
        /// <paramref name="interactive"/> (an admin ghost with Admin Interact on, who also skips the lock).
        /// </summary>
        void ServerOpenForGhost(NetworkConnection conn, bool interactive);

        /// <summary>Server: closes the screen for <paramref name="conn"/> if it has it open (the ghost flew out of range).</summary>
        void ServerCloseForGhost(NetworkConnection conn);
    }
}
