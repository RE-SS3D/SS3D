using FishNet.Connection;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.PlayerControl;
using UnityEngine;

namespace SS3D.Systems.Entities
{
    /// <summary>
    /// Makes minds and moves them between bodies. <see cref="ServerMove"/> is the only way a player changes body: joining,
    /// death, respawn, observing and an admin's Take control all go through it, as /tg/'s <c>mind.transfer_to</c>.
    /// </summary>
    public class MindSubSystem : NetworkSubSystem
    {
        [SerializeField]
        private GameObject _mindPrefab;

        private static EntitySubSystem Bodies => SubSystems.Get<EntitySubSystem>();

        /// <summary>Server: a new mind for <paramref name="player"/>, in no body yet.</summary>
        public Mind ServerCreateMind(Player player)
        {
            if (this.RefuseOnClient()) return null;
            Mind mind = Instantiate(_mindPrefab).GetComponent<Mind>();
            ServerManager.Spawn(mind.GameObject, player.Owner);
            mind.ServerSetPlayer(player);
            return mind;
        }

        /// <summary>
        /// Server: puts <paramref name="mind"/> in <paramref name="body"/>. A player already in there becomes a ghost, the body
        /// it leaves stays behind empty, and a ghost it leaves is gone. False when the body isn't in the world.
        /// </summary>
        public bool ServerMove(Mind mind, Entity body)
        {
            if (!IsServerInitialized || mind == null || body == null || !body.IsSpawned)
            {
                return false;
            }

            Entity left = mind.Body;
            if (left == body)
            {
                return true;
            }

            if (body.HasMind && ServerGhostize(body) == null)
            {
                return false;
            }

            // The old body first, so the player's client hears it lost one before it hears of the next.
            Release(left);
            body.ServerSetMind(mind);
            mind.ServerSetBody(body);
            ServerFocus(mind.Owner, body);
            Bodies.ServerPlayerBodyChanged(left, body);
            RemoveGhost(left);
            return true;
        }

        /// <summary>
        /// Server: an admin in <paramref name="admin"/> (their body or ghost) goes into <paramref name="body"/>, a person's, a
        /// creature's or a bot's; <paramref name="refusal"/> says why not.
        /// </summary>
        public bool TryServerTakeControl(Entity admin, Entity body, out string refusal)
        {
            refusal = ControlRefusal(admin, body);
            if (refusal == null && !ServerMove(admin.Mind, body))
            {
                refusal = "It isn't in the world";
            }

            return refusal == null;
        }

        /// <summary>Why an admin in <paramref name="admin"/> can't go into <paramref name="body"/>, or null when they can.</summary>
        public static string ControlRefusal(Entity admin, Entity body)
        {
            if (admin == null || !admin.HasMind)
            {
                return "Only from your own body or ghost";
            }

            if (admin == body)
            {
                return "That's you";
            }

            if (body.IsGhost)
            {
                return "That's a ghost";
            }

            return body.CanDie ? null : "Dead";
        }

        /// <summary>
        /// Server: takes <paramref name="mind"/> out of its body with nowhere to go yet, before a new body is spawned for it.
        /// </summary>
        public void ServerLeave(Mind mind)
        {
            if (this.RefuseOnClient()) return;
            Entity left = mind.Body;
            Release(left);
            mind.ServerSetBody(null);
            Bodies.ServerPlayerBodyChanged(left, null);
            RemoveGhost(left);
        }

        /// <summary>
        /// Server: puts the player in <paramref name="body"/> out of it, as a ghost standing where it is. Returns the ghost, or
        /// null when nobody was in it.
        /// </summary>
        public Entity ServerGhostize(Entity body)
        {
            if (this.RefuseOnClient()) return null;
            if (body == null || !body.HasMind)
            {
                return null;
            }

            if (body.IsGhost)
            {
                return body;
            }

            // Made where the body is, not at the prefab's origin: the camera follows the ghost from the moment the mind moves,
            // and one still at the world's origin sent the view across the station and back.
            Entity ghost = ServerSpawnGhost(body.FeetPosition, Quaternion.Euler(0f, body.transform.eulerAngles.y, 0f));
            return ghost != null && ServerMove(body.Mind, ghost) ? ghost : null;
        }

        /// <summary>Server: a ghost with nobody in it, for <see cref="ServerMove"/> to fill.</summary>
        public Entity ServerSpawnGhost(Vector3 position, Quaternion rotation)
        {
            if (this.RefuseOnClient()) return null;
            GameObject prefab = Bodies.GhostPrefab;
            if (prefab == null)
            {
                Log.Error(this, "No ghost prefab on the human prefab, so no player can leave a body", Logs.ServerOnly);
                return null;
            }

            Entity ghost = Instantiate(prefab, position, rotation).GetComponent<Entity>();
            ServerManager.Spawn(ghost.NetworkObject);
            return ghost;
        }

        /// <summary>
        /// Server: the tiles around a body are sent to the player in it, the nearest at once and the rest over the next ticks
        /// (<see cref="ObserverPacer.Focus"/>): waiting for the body to cross a tile left a new player looking at an empty map.
        /// </summary>
        public void ServerFocus(NetworkConnection player, Entity body)
        {
            if (this.RefuseOnClient()) return;
            if (player == null || !player.IsValid)
            {
                return;
            }

            player.SetFirstObject(body.NetworkObject);
            if (ServerManager.Objects != null)
            {
                body.ObserverPacer.Focus(ServerManager.Objects, player, body.transform.position);
            }
        }

        private static void Release(Entity body)
        {
            if (body != null && body.IsSpawned)
            {
                body.ServerSetMind(null);
            }
        }

        private void RemoveGhost(Entity body)
        {
            if (body != null && body.IsSpawned && body.IsGhost)
            {
                ServerManager.Despawn(body.NetworkObject);
            }
        }
    }
}
