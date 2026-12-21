using FishNet;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.PlayerControl;
using UnityEngine;

namespace SS3D.Systems.Entities
{
    /// <summary>
    /// Manages all minds in the game.
    /// </summary>
    public class MindSubSystem : NetworkSubSystem
    {
        [SerializeField]
        private GameObject _mindPrefab;

        [SerializeField]
        private Mind _emptyMind;

        private readonly SyncList<Mind> _spawnedMinds = new();

        public Mind EmptyMind => _emptyMind;

        /// <summary>
        /// Tried to get the player's mind.
        /// </summary>
        /// <param name="player"></param>
        /// <param name="mind"></param>
        /// <returns></returns>
        public bool TryGetMind(Player player, out Mind mind)
        {
            PlayerSubSystem playerSystem = SubSystems.Get<PlayerSubSystem>();
            // todo inspect do we really need to GetPlayer when we pass a player already?
            Player actualPlayer = playerSystem.GetPlayer(player.Owner);

            mind = _spawnedMinds.Find(spawnedMind => spawnedMind.player.Value == actualPlayer);

            if (mind != null)
            {
                return true;
            }

            mind = null;
            return false;
        }

        /// <summary>
        /// Returns if a user has a mind or not.
        /// </summary>
        /// <param name="player</param>
        /// <returns></returns>
        public bool HasMind(Player player)
        {
            Mind mind = _spawnedMinds.Find(spawnedMind => spawnedMind.player.Value == player);

            return mind != null;
        }

        /// <summary>
        /// Tries to create a mind for a user.
        /// </summary>
        /// <param name="player</param>
        /// <param name="createdMind"></param>
        /// <returns></returns>
        public bool TryCreateMind(Player player, out Mind createdMind)
        {
            if (this.RefuseOnClient())
            {
                createdMind = default;
                return false;
            }

            if (HasMind(player))
            {
                createdMind = null;
                return false;
            }

            Mind mind = Instantiate(_mindPrefab).GetComponent<Mind>();
            ServerManager.Spawn(mind.GameObject, player.Owner);

            mind.SetPlayer(player);

            createdMind = mind;
            return true;
        }

        /// <summary>
        /// Asks the server to execute a mind swap.
        /// </summary>
        /// <param name="origin"></param>
        /// <param name="target"></param>
        [AuthorityCheck(AuthorityKind.NoClientOwner)]
        [ServerRpc]
        public void CmdSwapMinds(Entity origin, Entity target, NetworkConnection networkConnection = null)
        {
            SwapMinds(origin, target);
        }

        /// <summary>
        /// Executes a mind swap.
        /// </summary>
        /// <param name="origin"></param>
        /// <param name="target"></param>
        public void SwapMinds(Entity origin, Entity target)
        {
            if (this.RefuseOnClient()) return;
            Mind originMind = origin.Mind;
            Mind targetMind = target.Mind;

            origin.SetMind(targetMind);
            target.SetMind(originMind);

            // SetMind(null) leaves an invalid (-1) owner on the body, which can't take a FirstObject.
            if (origin.Owner != null && origin.Owner.IsValid)
            {
                origin.Owner.SetFirstObject(origin.NetworkObject);
                if (InstanceFinder.ServerManager?.Objects != null)
                {
                    InstanceFinder.ServerManager.Objects.RebuildObservers(origin.Owner, timedOnly: false);
                }
            }

            if (target.Owner != null && target.Owner.IsValid)
            {
                target.Owner.SetFirstObject(target.NetworkObject);
                if (InstanceFinder.ServerManager?.Objects != null)
                {
                    InstanceFinder.ServerManager.Objects.RebuildObservers(target.Owner, timedOnly: false);
                }
            }
        }
    }
}