using System;
using System.Collections.Generic;
using Coimbra;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.Rounds;
using UnityEngine;
namespace SS3D.Systems.Entities
{
    /// <summary>
    /// Respawn (<c>sandbox-server.md</c> §4): a ghost asks the server for a fresh body. The server checks
    /// <see cref="ServerSettings.RespawnEnabled"/> and the cooldown, despawns the ghost and runs the normal
    /// spawn path, so the player always gets a new body at a spawn point. The sandbox profile removes the previous corpse.
    /// </summary>
    public partial class EntitySubSystem
    {
        private readonly RespawnCooldown _respawnCooldown = new();

        /// <summary>
        /// Bodies players left behind, dead or for another body. They aren't in <see cref="_spawnedPlayers"/> any more, so
        /// round end despawns them from here, or every death would leak a body into the next round.
        /// </summary>
        private readonly List<Entity> _emptiedBodies = new();
        private readonly Dictionary<string, Entity> _previousCorpseByPlayer = new(StringComparer.Ordinal);

        /// <summary>Client: fired when the server tells the local player when they may respawn (seconds from now).</summary>
        public event Action<int> LocalRespawnOffered;

        /// <summary>Client: fired when the local player respawned or the offer no longer applies.</summary>
        public event Action LocalRespawnWithdrawn;

        private static double Now => Time.realtimeSinceStartupAsDouble;

        private static ServerSettings Settings => SubSystems.Get<ServerSettingsService>().Current;

        /// <summary>
        /// Server: <paramref name="player"/>'s body died and their ghost took over; starts the cooldown and offers respawn. An
        /// observer an admin gave a body goes back to watching.
        /// </summary>
        public void RecordPlayerDeath(Player player, Entity corpse)
        {
            if (this.RefuseOnClient()) return;
            if (player == null || IsObserver(player))
                return;

            _previousCorpseByPlayer[player.Ckey] = corpse;
            _respawnCooldown.RecordDeath(player.Ckey, Now);
            ServerSettings settings = Settings;
            bool arrivalsClosed = SubSystems.Get<RoundSubSystem>().Holds.ArrivalsClosed;
            if (settings.RespawnEnabled && !arrivalsClosed && player.Owner != null && player.Owner.IsActive)
                TargetRespawnOffered(player.Owner, settings.RespawnCooldownSeconds);
        }

        /// <summary>Server: nobody respawns any more this round, so no ghost keeps the button.</summary>
        public void ServerWithdrawRespawns()
        {
            if (this.RefuseOnClient()) return;
            foreach (NetworkConnection conn in Observers)
                TargetRespawnWithdrawn(conn);
        }

        [AuthorityCheck(AuthorityKind.ServerDerived)]
        [ServerRpc(RequireOwnership = false)]
        public void CmdRespawn(NetworkConnection conn = null) => TryRespawn(conn, out _);

        /// <summary>Server: replaces the caller's ghost with a fresh body; <paramref name="refusal"/> says why not.</summary>
        public bool TryRespawn(NetworkConnection conn, out string refusal)
        {
            refusal = default;
            if (this.RefuseOnClient()) return false;
            Player player = SubSystems.Get<PlayerSubSystem>().GetPlayer(conn);
            TryGetSpawnedEntity(conn, out Entity current);
            bool isGhost = player != null && current != null && current.GetComponent<HumanoidGhostController>() != null;
            ServerSettings settings = Settings;
            RoundSubSystem round = SubSystems.Get<RoundSubSystem>();
            bool ongoing = round.CurrentRoundState == RoundState.Ongoing;
            int secondsLeft = player == null ? 0 : _respawnCooldown.SecondsLeft(player.Ckey, Now, settings.RespawnCooldownSeconds);

            refusal = RespawnRules.Refusal(settings.RespawnEnabled, ongoing, isGhost, secondsLeft, IsObserver(player), round.Holds.ArrivalsClosed);
            if (refusal != null)
            {
                Log.Information(this, "Respawn refused for {ckey}: {reason}", Logs.ServerOnly, player?.Ckey, refusal);
                if (conn != null && conn.IsActive && round.Holds.ArrivalsClosed)
                    TargetRespawnWithdrawn(conn);
                else if (conn != null && conn.IsActive)
                    TargetRespawnRefused(conn, secondsLeft);
                return false;
            }

            _respawnCooldown.Forget(player.Ckey);
            Mind mind = current.Mind;
            SubSystems.Get<MindSubSystem>().ServerLeave(mind);
            Entity body = SpawnPlayer(player, mind);
            if (body != null && _previousCorpseByPlayer.Remove(player.Ckey, out Entity corpse)
                && settings.RemoveCorpseOnRespawn && corpse != null)
            {
                _emptiedBodies.Remove(corpse);
                DespawnBody(corpse);
            }
            Log.Information(this, "Respawned {ckey} as {entity}", Logs.ServerOnly, player.Ckey, body != null ? body.name : "nothing");
            TargetRespawnWithdrawn(conn);
            return body != null;
        }

        /// <summary>
        /// Server: what the body holds goes first and is never let go (<see cref="ItemLifecycle"/>), then the body. Despawn
        /// alone: on a host FishNet keeps a despawned body until its own client has seen the despawn, and a body destroyed as
        /// well stays in that list for good (see the health-gib map's Pitfalls). One never spawned is destroyed.
        /// </summary>
        internal void DespawnBody(Entity body)
        {
            ItemLifecycle.ServerDeleteContents(body.gameObject);
            if (body.IsSpawned)
                ServerManager.Despawn(body.NetworkObject);
            else
                body.GameObject.Dispose(true);
        }

#if UNITY_EDITOR
        /// <summary>
        /// Automation only, with <see cref="SpawnBodyForTesting"/>: takes a living player's body away,
        /// skipping the respawn rules, so each PlayMode scenario starts from an undamaged, empty-handed body.
        /// Despawns like round end does, without clearing the mind first: removing ownership and
        /// despawning a Human in one tick makes the host client fail its nested spawns. Also clears observer
        /// status, so a scenario that observed does not leave the next one unable to respawn.
        /// </summary>
        public Mind DespawnBodyForTesting(Player player)
        {
            if (this.RefuseOnClient()) return null;
            if (player != null)
                _observerCkeys.Remove(player.Ckey);

            Entity current = GetSpawnedEntity(player);
            if (current == null)
                return null;

            Mind mind = current.Mind;
            _spawnedPlayers.Remove(current);
            mind.ServerSetBody(null);
            DespawnBody(current);
            return mind;
        }

        /// <summary>Automation only: spawns a player's body at a job spawn with <paramref name="mind"/>.</summary>
        public Entity SpawnBodyForTesting(Player player, Mind mind) => this.RefuseOnClient() ? null : SpawnPlayer(player, mind);
#endif

        /// <summary>Server, round end: despawns every body a player left that is still in the world.</summary>
        private void DespawnCorpses()
        {
            foreach (Entity corpse in _emptiedBodies)
            {
                if (corpse == null || !corpse.IsSpawned)
                    continue;

                DespawnBody(corpse);
            }

            _emptiedBodies.Clear();
            _previousCorpseByPlayer.Clear();
        }

        [TargetRpc]
        private void TargetRespawnOffered(NetworkConnection conn, int secondsFromNow) => LocalRespawnOffered?.Invoke(secondsFromNow);

        [TargetRpc]
        private void TargetRespawnRefused(NetworkConnection conn, int secondsLeft)
        {
            if (secondsLeft > 0)
                LocalRespawnOffered?.Invoke(secondsLeft);
        }

        [TargetRpc]
        private void TargetRespawnWithdrawn(NetworkConnection conn) => LocalRespawnWithdrawn?.Invoke();
    }
}
