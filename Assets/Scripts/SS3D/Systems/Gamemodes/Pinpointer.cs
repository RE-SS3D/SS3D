#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using UnityEngine;

namespace SS3D.Systems.Gamemodes
{
    /// <summary>
    /// The disk pinpointer (MVP1 M14; plan <c>disk-pinpointer.plan.md</c>). It starts off and turns on or off with Use
    /// (E) in hand or the radial menu's Turn on / Turn off (SS14's pinpointer toggles the same way). While it is on and
    /// sits in one of a body's own slots (a hand, a pocket, the belt, suit storage: as in /tg/, where its sprite shows the
    /// arrow wherever it is in view, owner 2026-12-20), the server sends that body's player a bearing and a band toward
    /// the nearest nuclear authentication disk, a few times a second and only to them; the disk's position never leaves
    /// the server. Inside a bag it reads nothing. The Main HUD reads <see cref="ClientReading"/> from the local body's slots.
    /// </summary>
    /// <remarks>
    /// The carrier is polled on the send tick rather than tracked from slot events: a pick-up, a drop, a swap to
    /// another body and a reconnect (new connection on the same body) all read as "the holder connection changed",
    /// which starts a new session. Readings and stops carry the session so a late message from an earlier hold is
    /// dropped (<see cref="PinpointerRules.Accepts"/>).
    /// </remarks>
    [RequireComponent(typeof(Item))]
    public sealed class Pinpointer : InteractionTargetNetworkBehaviour, IToggleable
    {
        /// <summary>The pinpointer prefab's item id (its asset GUID), for server spawns; <c>Playtest1ItemContentTests</c> guards it.</summary>
        public const string AssetId = "c59a799e3a7795440a35af8c11404df2";

        // Server scratch, reused across ticks and pinpointers (main thread only).
        [RoundScoped]
        private static readonly List<NukeCard> Disks = new();

        private static readonly List<Vector3> DiskPositions = new();

        private Item _item;

        private readonly SyncVar<bool> _on = new();

        // Server.
        private NetworkConnection _holderConnection;
        private uint _serverSession;
        private float _nextSendAt;

        // Client (holder only).
        private uint _clientSession;
        private PinpointerReading _clientReading = PinpointerReading.Unknown;

        /// <summary>Whether it is switched on (synced).</summary>
        public bool IsOn => _on.Value;

        /// <summary>Client: what this pinpointer shows the local holder: Off while switched off, Unknown until the first reading.</summary>
        public PinpointerReading ClientReading => _on.Value ? _clientReading : PinpointerReading.Off;

        protected override void OnAwake()
        {
            base.OnAwake();
            _item = GetComponent<Item>();
        }

        public bool GetState() => _on.Value;

        /// <summary>Server (the toggle interaction runs there): switches it on or off and sends at once.</summary>
        public void Toggle()
        {
            if (!IsServerInitialized)
                return;

            _on.Value = !_on.Value;
            _nextSendAt = 0f;
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[] { new ToggleInteraction() };

        private void Update()
        {
            if (!IsServerInitialized || Time.time < _nextSendAt)
                return;

            _nextSendAt = Time.time + 1f / PinpointerRules.UpdatesPerSecond;
            ServerTick();
        }

        public override void OnStopServer()
        {
            StopHolder();
            base.OnStopServer();
        }

        [Server]
        private void ServerTick()
        {
            Entity holder = _on.Value ? CarryingEntity() : null;
            NetworkConnection connection = holder != null && holder.Owner != null && holder.Owner.IsActive
                ? holder.Owner
                : null;

            if (connection != _holderConnection)
            {
                StopHolder();
                if (connection != null)
                {
                    _holderConnection = connection;
                    _serverSession++;
                }
            }

            if (_holderConnection == null)
                return;

            PinpointerReading reading = Read(holder);
            TargetReading(_holderConnection, _serverSession, (byte)reading.Band, reading.WorldYaw);
        }

        [Server]
        private void StopHolder()
        {
            if (_holderConnection != null && _holderConnection.IsActive)
                TargetStop(_holderConnection, _serverSession);

            _holderConnection = null;
        }

        /// <summary>The body that has this item in one of its own slots (hand, pocket, belt, worn), else null (bag, floor).</summary>
        private Entity CarryingEntity()
        {
            AttachedContainer container = _item != null ? _item.Container : null;
            if (container == null)
                return null;

            HumanInventory inventory = container.GetComponentInParent<HumanInventory>();
            return inventory != null && inventory.HasContainer(container) ? inventory.GetComponentInParent<Entity>() : null;
        }

        /// <summary>Server: bearing and band from the holder to the nearest live disk (Decision 5: re-picked every tick).</summary>
        [Server]
        private PinpointerReading Read(Entity holder)
        {
            Vector3 from = holder.transform.position;
            Disks.Clear();
            DiskPositions.Clear();
            foreach (NukeCard disk in SceneRegistry<NukeCard>.All)
            {
                if (disk == null)
                    continue;

                Disks.Add(disk);
                DiskPositions.Add(disk.transform.position);
            }

            int nearestIndex = PinpointerRules.Nearest(from, DiskPositions);
            if (nearestIndex < 0)
                return PinpointerReading.Unknown;

            NukeCard nearest = Disks[nearestIndex];
            Vector3 target = DiskPositions[nearestIndex];
            PinpointerBand band = PinpointerRules.Band(PinpointerRules.PlanarDistance(from, target), CarriedBy(nearest, holder));
            return new PinpointerReading(band, PinpointerRules.PlanarYaw(from, target));
        }

        /// <summary>The disk is somewhere in the holder's own container tree (hand, pocket, nested bag).</summary>
        private static bool CarriedBy(NukeCard disk, Entity holder)
        {
            Component node = disk;
            for (int depth = 0; node != null && depth <= 32; depth++)
            {
                if (node == holder)
                    return true;

                node = NukeOpsWorld.HolderOf(node);
            }

            return false;
        }

        [TargetRpc]
        private void TargetReading(NetworkConnection connection, uint session, byte band, float worldYaw)
        {
            if (!PinpointerRules.Accepts(_clientSession, session))
                return;

            _clientSession = session;
            _clientReading = new PinpointerReading((PinpointerBand)band, worldYaw);
        }

        [TargetRpc]
        private void TargetStop(NetworkConnection connection, uint session)
        {
            if (!PinpointerRules.Accepts(_clientSession, session))
                return;

            _clientSession = session;
            _clientReading = PinpointerReading.Unknown;
        }

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            Disks.Clear();
            return 0;
        }
    }
}
