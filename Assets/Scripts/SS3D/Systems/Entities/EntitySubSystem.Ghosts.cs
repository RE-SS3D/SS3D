using System;
using FishNet.Connection;
using FishNet.Object;

namespace SS3D.Systems.Entities
{
    /// <summary>
    /// What a ghost does that another system answers (<c>observer.md</c> §3): its point, which only ghosts read, and an
    /// admin ghost's Admin Interact, which the admin log records (<c>admin-tools.md</c> §4). Events on this session-owned
    /// subsystem rather than static ones on the ghost, so Entities depends on neither ActionMessages nor Admin and nothing
    /// outlives the session (SS3D0013).
    /// </summary>
    public partial class EntitySubSystem
    {
        /// <summary>Server: a ghost pointed, at the target when the point landed on it, else at a bare spot (null).</summary>
        public event Action<NetworkObject, NetworkObject> ServerGhostPointed;

        /// <summary>Owner: the local ghost pointed; the owner shows its own line, as the living do.</summary>
        public event Action<NetworkObject, NetworkObject> OwnerGhostPointed;

        /// <summary>Server: an admin ghost did something (connection, target key, target name, action key, words).</summary>
        public event Action<NetworkConnection, string, string, string, string> ServerAdminGhostActed;

        public void RaiseServerGhostPointed(NetworkObject ghost, NetworkObject target) => ServerGhostPointed?.Invoke(ghost, target);

        public void RaiseOwnerGhostPointed(NetworkObject ghost, NetworkObject target) => OwnerGhostPointed?.Invoke(ghost, target);

        public void RaiseServerAdminGhostActed(NetworkConnection conn, string targetKey, string targetName, string key, string text) =>
            ServerAdminGhostActed?.Invoke(conn, targetKey, targetName, key, text);
    }
}
