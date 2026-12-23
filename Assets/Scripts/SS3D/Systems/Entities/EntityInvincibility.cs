#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using FishNet;
using FishNet.Object;
using UnityEngine;

namespace SS3D.Systems.Entities
{
    /// <summary>
    /// Authoring invincibility: no health damage and no fall into open space, so a builder can walk across open space
    /// while testing a map. A body still floats when the station's gravity is off (gravity.md §2). One flag per
    /// connection, switched by the map editor's Player Invincible setting, the editor toolbar's Invulnerable toggle and
    /// the <c>invulnerable</c> console command alike (<c>MapEditorSubSystem</c>).
    /// <para>
    /// Keyed by connection, not entity, so it survives respawns. The server holds the authoritative
    /// set (damage, environment, server-side movement); the owning client mirrors its own flag for
    /// predicted / owner-driven movement. No SyncVar: observers only see the replicated transform.
    /// </para>
    /// <para>
    /// An admin's godmode (the admin inspector) is keyed by body instead and is server-only: no health damage or
    /// environment, but the owner's own movement still floats in space.
    /// </para>
    /// </summary>
    public static class EntityInvincibility
    {
        private static readonly HashSet<int> ServerClientIds = new();
        private static readonly HashSet<NetworkObject> ServerBodies = new();

        /// <summary>Owner-client mirror of this connection's flag.</summary>
        public static bool LocalPlayerInvincible { get; set; }

        /// <summary>Client: the Map Editor has pushed its Invincible setting this session (it does on the first opening).</summary>
        public static bool EditorSettingSent { get; set; }

        /// <summary>Client: the server's answer for this connection, whichever way it was set; it counts as the session's setting.</summary>
        public static void MirrorServer(bool invincible)
        {
            LocalPlayerInvincible = invincible;
            EditorSettingSent = true;
        }

        /// <summary>Client: forget this connection's own flag, on leaving a server.</summary>
        public static void ForgetLocal()
        {
            LocalPlayerInvincible = false;
            EditorSettingSent = false;
        }

        public static void SetServer(int clientId, bool invincible)
        {
            if (invincible)
                ServerClientIds.Add(clientId);
            else
                ServerClientIds.Remove(clientId);
        }

        public static void ClearServer(int clientId) => ServerClientIds.Remove(clientId);

        /// <summary>Server: whether <see cref="SetServer"/> made <paramref name="clientId"/>'s player invincible.</summary>
        public static bool IsServerClient(int clientId) => ServerClientIds.Contains(clientId);

        /// <summary>Server: an admin's godmode on one body, whoever controls it.</summary>
        public static void SetServerBody(NetworkObject body, bool invincible)
        {
            ServerBodies.RemoveWhere(stored => stored == null);
            if (invincible)
                ServerBodies.Add(body);
            else
                ServerBodies.Remove(body);
        }

        /// <summary>Server: whether <see cref="SetServerBody"/> made <paramref name="body"/> invincible.</summary>
        public static bool IsServerBody(NetworkObject body) => body != null && ServerBodies.Contains(body);

        /// <summary>
        /// Forget every flag. The set is static, so without this a host that stops and starts again in the same process
        /// (or the next editor PlayMode run, with domain reload off) inherits the last session's invincible builders.
        /// </summary>
        public static void ResetAll()
        {
            ServerClientIds.Clear();
            ServerBodies.Clear();
            ForgetLocal();
        }

        /// <summary>Cheap early-out for per-tick callers.</summary>
        public static bool AnyActive => LocalPlayerInvincible || ServerClientIds.Count > 0 || ServerBodies.Count > 0;

        public static bool IsInvincible(Component component)
        {
            if (component == null || !AnyActive)
                return false;

            NetworkObject networkObject = component.GetComponentInParent<NetworkObject>();
            if (InstanceFinder.IsServerStarted && IsServerBody(networkObject))
                return true;

            if (networkObject == null || !networkObject.Owner.IsValid)
                return false;

            if (InstanceFinder.IsServerStarted && ServerClientIds.Contains(networkObject.Owner.ClientId))
                return true;

            return networkObject.IsOwner && LocalPlayerInvincible;
        }
    }
}
