using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Core;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Generated;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Interactions;
using SS3D.Systems.Comms;
using SS3D.Systems.Examine;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// The case one buyer's few goodies come in (cargo.md §5, /tg/ <c>lockbox/order</c>): carried, and locked until the buyer's ID
    /// opens it. One nobody bought, such as one from the map editor, answers to any ID.
    /// </summary>
    public sealed class OrderCase : InteractionTargetNetworkBehaviour, IStorageAccessGate, IEmaggable, IExamineNameProvider, IExamineContentProvider
    {
        private const string FeedHeader = "Order case";

        [SerializeField]
        private AttachedContainer _storage;

        private readonly SyncVar<bool> _locked = new(true);
        private readonly SyncVar<bool> _broken = new();
        private readonly SyncVar<uint> _buyerRecord = new();
        private readonly SyncVar<string> _buyer = new(string.Empty);

        private IInteraction[] _interactions;

        public bool IsLocked => _locked.Value;

        /// <inheritdoc />
        public bool AllowsStorageAccess => !_locked.Value;

        public AttachedContainer Storage => _storage;

        bool IEmaggable.Emagged => _broken.Value;

        /// <summary>Server: packs <paramref name="pack"/> in it with its slip, and locks it to the buyer.</summary>
        public void ServerPack(SupplyPack pack, CrateShipment shipment)
        {
            if (this.RefuseOnClient()) return;
            _buyerRecord.Value = shipment.Opener.Value;
            _buyer.Value = shipment.OrderedBy.Trim();
            if (!SubSystems.TryGet(out ItemSubSystem items))
            {
                return;
            }

            List<ObjectAssetReference> contents = SupplyPacker.Draw(pack);
            ManifestError error = SupplyPacker.RollError(pack, contents.Count, true);
            SupplyPacker.Fill(items, pack, contents, _storage, transform, error);
            SupplyPacker.AddSlip(items, Items.Paper, _storage, transform, pack, contents, shipment, error);
        }

        /// <summary>Server: locks or unlocks it for the buyer's ID in <paramref name="inventory"/>. Another's is told so.</summary>
        public bool ServerTrySetLocked(HumanInventory inventory, bool locked)
        {
            if (this.RefuseOnClient()) return false;
            if (_locked.Value == locked || _broken.Value || inventory == null)
            {
                return false;
            }

            if (!AccessCredentialResolver.TryResolveBoundRecord(inventory, out CrewRecordId record, out _)
                || (_buyerRecord.Value != CrewRecordId.None && record.Value != _buyerRecord.Value))
            {
                if (inventory.Owner != null && SubSystems.TryGet(out CommsSubSystem comms))
                {
                    comms.SendPrivateFeed(inventory.Owner, FeedHeader, "Incorrect bank account!");
                }

                return false;
            }

            _locked.Value = locked;
            if (locked)
            {
                SupplyPacker.CloseStorageUIs(this);
            }

            return true;
        }

        /// <inheritdoc />
        public bool ServerEmag()
        {
            if (this.RefuseOnClient()) return false;
            if (_broken.Value)
            {
                return false;
            }

            _broken.Value = true;
            _locked.Value = false;
            return true;
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[] { new LockInteraction(this, false), new LockInteraction(this, true) };

        public string ExamineName(string name) => string.IsNullOrEmpty(_buyer.Value)
            ? name
            : ExamineText.Get(ExamineCargoKeys.OrderCase, ExamineCargoKeys.OrderCaseFallback, _buyer.Value);

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections) =>
            sections.Add(new ExamineSection(!_locked.Value
                ? ExamineText.Get(ExamineCargoKeys.Unlocked, ExamineCargoKeys.UnlockedFallback)
                : string.IsNullOrEmpty(_buyer.Value)
                    ? ExamineText.Get(ExamineCargoKeys.LockedAnyId, ExamineCargoKeys.LockedAnyIdFallback)
                    : ExamineText.Get(ExamineCargoKeys.LockedOrderer, ExamineCargoKeys.LockedOrdererFallback, _buyer.Value)));

        /// <summary>The ID check needs the server's records, so it waits for Start.</summary>
        private sealed class LockInteraction : IUseInteraction
        {
            private readonly OrderCase _case;
            private readonly bool _locks;

            public LockInteraction(OrderCase orderCase, bool locks)
            {
                _case = orderCase;
                _locks = locks;
            }

            public int Priority => _locks ? 15 : 40;

            public string GetName(InteractionEvent e) => _locks ? "Lock" : "Unlock";

            public Sprite GetIcon(InteractionEvent e) =>
                InteractionIconLookup.Get(_locks ? InteractionIcons.Lock : InteractionIcons.Unlock);

            public bool CanInteract(InteractionEvent e) =>
                _case != null && _case.IsLocked != _locks && !_case._broken.Value
                && e.Source.GetComponentInParent<HumanInventory>() != null
                && InteractionExtensions.RangeCheck(e);

            public bool Start(InteractionEvent e, InteractionReference reference)
            {
                if (CanInteract(e))
                {
                    _case.ServerTrySetLocked(e.Source.GetComponentInParent<HumanInventory>(), _locks);
                }

                return false;
            }
        }
    }
}
