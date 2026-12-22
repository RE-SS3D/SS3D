#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using System;
using Coimbra;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Entities.Events;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Observing;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Networking;
using UnityEngine;

namespace SS3D.Systems.Entities
{
    /// <summary>
    /// Base class for all things that can be controlled by a player.
    /// </summary>
    [Serializable]
    public class Entity : NetworkActor
    {
        /// <summary>
        /// A reference point to use for this Entities perspective
        /// </summary>
        public GameObject ViewPoint;
        public event Action<Mind> OnMindChanged;

        private readonly SyncVar<Mind> _mind = new();

        /// <summary>The mind in this body; null for none. <see cref="MindSubSystem.ServerMove"/> is what changes it.</summary>
        public Mind Mind => _mind.Value;

        /// <summary>Whether a player's mind is in this body, connected or not.</summary>
        public bool HasMind => _mind.Value != null;

        /// <summary>A ghost: a body with nothing to it, which goes when its mind leaves.</summary>
        public bool IsGhost => TryGetComponent(out HumanoidGhostController _);

        /// <summary>The ckey of the player in this body; null for none.</summary>
        public string Ckey => HasMind && Mind.player.Value != null ? Mind.player.Value.Ckey : null;

        private HumanInventory _cachedHumanInventory;

        /// <summary>Where it stands on the floor: a ghost that leaves it starts there.</summary>
        public virtual Vector3 FeetPosition => transform.position;

        /// <summary>Whether <see cref="SceneRegistry{T}"/> lists it: the bodies the field of view hides and locker doors meet.</summary>
        protected virtual bool ListedAsPerson => true;

        /// <summary>Whether this body sees through a field of view; a ghost sees everything (observer.md §2, fov.md §5).</summary>
        public bool HasFieldOfView => !IsGhost;

        /// <summary>Cached inventory lookup for hot paths (airlock proximity, etc.).</summary>
        public bool TryGetHumanInventory(out HumanInventory inventory)
        {
            if (_cachedHumanInventory == null)
                TryGetComponent(out _cachedHumanInventory);

            inventory = _cachedHumanInventory;
            return inventory != null;
        }

        private const float ObserverGridCheckIntervalSeconds = 0.25f;

        private Vector2Int? _lastObserverGridCell;
        private float _nextObserverGridCheckTime;

        protected override void OnAwake()
        {
            base.OnAwake();
            _mind.OnChange += SyncMind;
        }

        protected override void OnStart()
        {
            base.OnStart();

            OnSpawn();
        }

        private void Update()
        {
            if (!IsServerInitialized)
                return;

            NetworkConnection owner = Owner;
            if (!owner.IsValid || owner.FirstObject != NetworkObject)
                return;

            float now = Time.unscaledTime;
            if (now < _nextObserverGridCheckTime)
                return;

            _nextObserverGridCheckTime = now + ObserverGridCheckIntervalSeconds;

            Vector2Int gridCell = TileObserverConstants.GetHashGridCell(transform.position);
            if (_lastObserverGridCell == gridCell)
                return;

            _lastObserverGridCell = gridCell;
            ServerManager.Objects.RebuildObservers(owner, timedOnly: false);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            // Spawned bodies only: preview dummies never start, so the FOV culler never touches them.
            if (ListedAsPerson)
            {
                SceneRegistry<Entity>.Register(this);
            }
        }

        public override void OnStopClient()
        {
            SceneRegistry<Entity>.Unregister(this);
            base.OnStopClient();
        }

        private void OnSpawn()
        {
            OnMindChanged?.Invoke(Mind);
        }

        public override void OnOwnershipClient(NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);

            // Whoever holds an item owns it (Hand gives ownership on pickup), and some entities are items: a severed
            // head carries a Human. Picking one up or dropping it says nothing about whose body it is; its mind does.
            if (IsItem)
            {
                return;
            }

            // Reclaim restores ownership without changing Mind SyncVar — HUD listens to this
            // event, but lobby used to wait only on SpawnedPlayersUpdated (which does not re-fire).
            if (IsOwner)
            {
                InvokeLocalPlayerObjectChanged();
            }
            else if (prevOwner != null && prevOwner == LocalConnection)
            {
                new LocalPlayerObjectChanged(GameObject, false).Invoke(this);
            }
        }

        protected override void OnDestroyed()
        {
            base.OnDestroyed();

            if (IsLocalBody)
            {
                LocalPlayerObjectChanged localPlayerObjectChanged = new(GameObject, false);
                localPlayerObjectChanged.Invoke(this);
            }
        }

        /// <summary>
        /// Leaving never says the local body is gone: by the time it is destroyed it is no longer owned, so
        /// <see cref="OnDestroyed"/> stays quiet. Say it once here, so what follows the body (HUD, vision, audio, screen
        /// effects, examine) lets go of the finished session's.
        /// </summary>
        [SessionReset(StateScope.Session, ResetExpect.Clears, Reason = "listeners follow the local body, and leaving never announces it gone")]
        private static int AnnounceNoLocalBody()
        {
            if (!UnityEngine.Application.isPlaying)
            {
                return 0;
            }

            new LocalPlayerObjectChanged(null, false).Invoke(null);
            return 0;
        }

        // An entity that is also an item (a severed head) is owned by whoever holds it.
        private bool IsItem => TryGetComponent(out Item _);

        // The local player's body: theirs to own, or their mind is in it. For an item only the mind counts.
        private bool IsLocalBody => (IsOwner && !IsItem)
            || (Mind?.player.Value != null && Mind.player.Value.IsLocalConnection);

        private void InvokeLocalPlayerObjectChanged()
        {
            if (!IsLocalBody)
            {
                return;
            }

            LocalPlayerObjectChanged localPlayerObjectChanged = new(GameObject, true);
            localPlayerObjectChanged.Invoke(this);
        }

        /// <summary>
        /// Called by FishNet when the value of _mind is synced.
        /// </summary>
        /// <param name="oldMind">Value before sync</param>
        /// <param name="newMind">Value after sync</param>
        /// <param name="asServer">Is the sync is being called as the server (host and server only)</param>
        public void SyncMind(Mind oldMind, Mind newMind, bool asServer)
        {
            if (!asServer && IsHostInitialized)
            {
                return;
            }

            OnMindChanged?.Invoke(_mind.Value);
            InvokeLocalPlayerObjectChanged();
        }

        /// <summary>Server, for <see cref="MindSubSystem"/>: the mind in this body, null for none, and with it who owns it.</summary>
        internal void ServerSetMind(Mind mind)
        {
            _mind.Value = mind;
            // An empty body has no owner, or a dead player still gets their corpse's TargetRpcs (hit flash). Nor has one whose
            // player is away: they get it back when they reconnect (EntitySubSystem.TryReclaimEntity).
            if (mind == null || !mind.Owner.IsValid)
            {
                RemoveOwnership();
                return;
            }

            GiveOwnership(mind.Owner);
        }

        /// <summary>Server: whether it lives, so <see cref="Kill"/> does something: false for the dead and for a ghost.</summary>
        public virtual bool CanDie => false;

        /// <summary>Server: this body dies, and a player in it leaves it as a ghost.</summary>
        public virtual void Kill()
        {
        }

        /// <summary>
        /// Server: it bursts (/tg/ <c>living/proc/gib</c>). It dies first, so a player in it leaves as a ghost, and leaves
        /// what its kind leaves: a person's limbs, organs and blood, a creature's blood, a machine's parts. False, with
        /// <paramref name="refusal"/> saying why, when it can't: a ghost has nothing to burst.
        /// </summary>
        public virtual bool TryServerGib(out string refusal)
        {
            refusal = "it has no body to burst";
            return false;
        }

        /// <summary>
        /// Server: it turns to ash (/tg/ <c>dust</c>). It dies first, as for <see cref="TryServerGib"/>; what it carried is
        /// destroyed and a pile of ash is left where it was. False, with <paramref name="refusal"/> saying why, when it can't.
        /// </summary>
        public virtual bool TryServerDust(out string refusal)
        {
            refusal = "it has no body to dust";
            return false;
        }

        /// <summary>
        /// Server, for a body that died: the player in it becomes a ghost and may respawn, and the corpse keeps whose it was for
        /// the ghost jump list. False when nobody was in it, or they couldn't leave.
        /// </summary>
        protected bool ServerLeaveAsGhost()
        {
            if (!HasMind)
            {
                return false;
            }

            Player player = Mind.player.Value;
            string characterName = Mind.DisplayName;
            if (SubSystems.Get<MindSubSystem>().ServerGhostize(this) == null)
            {
                return false;
            }

            CorpseOwner.Mark(gameObject, player, characterName);
            SubSystems.Get<EntitySubSystem>().RecordPlayerDeath(player, this);
            return true;
        }
    }
}