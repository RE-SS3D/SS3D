using FishNet;
using FishNet.Object;
using SS3D.Logging;
using System.Runtime.CompilerServices;

namespace SS3D.Core.Behaviours
{
    /// <summary>
    /// Guards for code that belongs to one side, in place of FishNet's <c>[Server]</c> and <c>[Client]</c>, which SS3D's
    /// builds compile out (SS3D0012). They refuse only the wrong side of a live session: an object that isn't spawned
    /// (EditMode tests, setup before Spawn) and a peer without a session pass, where a bare <c>IsServerInitialized</c>
    /// throws or refuses. Start a method with <c>if (this.RefuseOnClient()) return;</c>.
    /// </summary>
    public static class PeerGuard
    {
        /// <summary>This peer only joined the game, and <paramref name="behaviour"/> is spawned: the server owns its state.</summary>
        public static bool IsRemoteClient(this NetworkBehaviour behaviour)
        {
            NetworkObject networkObject = behaviour.NetworkObject;
            return networkObject != null && networkObject.IsSpawned && !networkObject.IsServerInitialized;
        }

        /// <summary>This peer only joined the game. For code without a NetworkBehaviour of its own.</summary>
        public static bool IsRemoteClient() => InstanceFinder.IsClientOnlyStarted;

        /// <summary>True, with a warning naming the method, when a remote client runs server code: return at once.</summary>
        public static bool RefuseOnClient(this NetworkBehaviour behaviour, [CallerMemberName] string method = null) =>
            behaviour.IsRemoteClient() && Refuse(behaviour, method, "the server");

        /// <summary>As <see cref="RefuseOnClient(NetworkBehaviour, string)"/>, for static code and plain classes.</summary>
        public static bool RefuseOnClient(object sender, [CallerMemberName] string method = null) =>
            IsRemoteClient() && Refuse(sender, method, "the server");

        /// <summary>True, with a warning naming the method, when client code runs on a peer that hasn't this object as a client.</summary>
        public static bool RefuseOffClient(this NetworkBehaviour behaviour, [CallerMemberName] string method = null)
        {
            NetworkObject networkObject = behaviour.NetworkObject;
            return networkObject != null && networkObject.IsSpawned && !networkObject.IsClientInitialized
                && Refuse(behaviour, method, "a client");
        }

        private static bool Refuse(object sender, string method, string side)
        {
            Log.Warning(sender, "{method} only runs on {side}; refused here", Logs.Generic, method, side);
            return true;
        }
    }
}
