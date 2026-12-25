using System.Collections.Generic;
using System.Linq;
using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Vehicles
{
    /// <summary>
    /// A vehicle's key (/tg/ <c>ridden.dm</c>): a click with it puts it in, whoever does it; it stays in when the rider gets
    /// off; only a rider takes it out. It shows in the keyhole, where its container is, and goes when the vehicle does.
    /// </summary>
    public sealed class VehicleIgnition : InteractionTargetNetworkBehaviour, IStorageCondition, IExamineContentProvider
    {
        [SerializeField]
        private RiddenVehicle _vehicle;

        [SerializeField]
        [Tooltip("Holds the key, one place, at the keyhole: the key hangs there as it stands in the lock.")]
        private AttachedContainer _slot;

        private float _nextWarning;

        public bool HasKey => Key != null;

        /// <summary>The key in it, or null.</summary>
        public Item Key => _slot != null ? _slot.Items.FirstOrDefault(item => item != null) : null;

        /// <summary>Whether <paramref name="item"/> is the key this vehicle takes, one in it already or not.</summary>
        public bool Fits(Item item) =>
            item != null && item.Asset != null && _vehicle != null && _vehicle.Profile.Key != null && item.Asset.Id == _vehicle.Profile.Key.Id;

        /// <summary><paramref name="body"/> rides it, so may take the key out.</summary>
        public bool IsRider(GameObject body) => body != null && _vehicle != null && _vehicle.Sitter == body;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            new IInteraction[] { new InsertKeyInteraction(this), new TakeKeyInteraction(this) };

        public override void OnStopServer()
        {
            // /tg/ Destroy: the key in it goes with it.
            if (InstanceFinder.IsServerStarted && _slot != null)
            {
                ItemLifecycle.ServerDeleteContents(_slot.gameObject);
            }

            base.OnStopServer();
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections) =>
            sections.Add(new ExamineSection(HasKey
                ? ExamineText.Get(ExamineDeviceKeys.VehicleKeyIn, ExamineDeviceKeys.VehicleKeyInFallback)
                : ExamineText.Get(ExamineDeviceKeys.VehicleKeyNone, ExamineDeviceKeys.VehicleKeyNoneFallback), ExamineBand.Close));

        /// <summary>Server: puts the key from a hand in, or says that there is one.</summary>
        public void ServerInsert(Item item, NetworkObject actor)
        {
            if (!IsServerInitialized || !Fits(item))
            {
                return;
            }

            if (HasKey)
            {
                Warn(ActionMessageKeys.VehicleHasKey, actor);
                return;
            }

            SingleSlotOps.Insert(_slot, item);
        }

        /// <summary>Server: its rider steers without a key; says so at most every <see cref="DriveRules.KeyLineSeconds"/>.</summary>
        public void ServerWarnNoKey(NetworkObject rider)
        {
            if (IsServerInitialized && Time.time >= _nextWarning)
            {
                _nextWarning = Time.time + DriveRules.KeyLineSeconds;
                Warn(ActionMessageKeys.VehicleNoKey, rider);
            }
        }

        bool IStorageCondition.CanStore(AttachedContainer container, Item item) => Fits(item);

        bool IStorageCondition.CanRemove(AttachedContainer container, Item item) => true;

        private void Warn(string key, NetworkObject actor)
        {
            if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Warn(key, actor, item: NetworkObject);
            }
        }
    }
}
