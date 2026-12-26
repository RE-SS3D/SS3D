using System.Collections.Generic;
using System.Linq;
using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// /tg/ <c>mop_bucket/janitorialcart</c> (cleaning.md §4): a mop bucket on wheels with a place for the rest of the Janitor's
    /// kit, a trash bag, a mop, a push broom, a spray bottle, a light replacer and four wet floor signs, each a
    /// <see cref="CartSlot"/> that shows what it holds. A click with one of them puts it in its place; an empty hand takes what
    /// it clicks, or from the menu. The bucket is the cart's own <see cref="SubstanceContainer"/>, so vessels pour into it and a
    /// mop is wetted in it (<see cref="MopBucket"/>) as in any bucket: /tg/ wets with the right button and stores with the left,
    /// here a mop is wetted by clicking the bucket and put away by clicking the rest.
    /// </summary>
    [RequireComponent(typeof(SubstanceContainer))]
    public sealed class JanitorialCart : InteractionTargetNetworkBehaviour, IExamineContentProvider
    {
        /// <summary>How far off the bucket a click still counts as on it (m).</summary>
        private const float BucketTolerance = 0.03f;

        [SerializeField]
        [Tooltip("In the order the menu lists them.")]
        private CartSlot[] _slots;

        [SerializeField]
        [Tooltip("The place for the trash bag, one of the slots.")]
        private CartSlot _bagSlot;

        [SerializeField]
        [Tooltip("Round the mop bucket: a mop clicked here is wetted, not put away.")]
        private Collider _bucketShape;

        private SubstanceContainer _bucket;

        public IReadOnlyList<CartSlot> Slots => _slots;

        public SubstanceContainer Bucket => _bucket != null ? _bucket : _bucket = GetComponent<SubstanceContainer>();

        /// <summary>The trash bag on it, or null.</summary>
        public TrashBag Bag => SingleSlotOps.ItemIn<TrashBag>(_bagSlot.Container);

        /// <summary>Everything on it, in the order of its places.</summary>
        public IEnumerable<Item> Carried => _slots.SelectMany(slot => slot.Container.Items).Where(item => item != null);

        /// <summary>The place <paramref name="item"/> goes, whether or not there is room; null when it has none.</summary>
        public CartSlot SlotFor(Item item)
        {
            foreach (CartSlot slot in _slots)
            {
                if (slot.Takes(item))
                {
                    return slot;
                }
            }

            return null;
        }

        public bool IsOnBucket(Vector3 point) =>
            _bucketShape != null && (_bucketShape.ClosestPoint(point) - point).sqrMagnitude < BucketTolerance * BucketTolerance;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            bool mopInBucket = interactionEvent.HasPoint && IsOnBucket(interactionEvent.Point)
                && interactionEvent.Source is Item held && held.TryGetComponent(out Mop _);
            List<IInteraction> interactions = new()
            {
                new StoreOnCartInteraction(this, mopInBucket),
                new PutInCartBagInteraction(_bagSlot),
                new DumpCartInteraction(this),
            };

            // As /tg/: the only thing on it comes with a click, of several one is picked from the menu.
            CartSlot[] filled = _slots.Where(slot => slot.Stored != null).ToArray();
            foreach (CartSlot slot in filled)
            {
                interactions.Add(filled.Length == 1 ? new TakeFromCartInteraction(slot) : new PickFromCartInteraction(slot));
            }

            return interactions.ToArray();
        }

        public override void OnStopServer()
        {
            // /tg/ Destroy: what is on it goes with it.
            if (InstanceFinder.IsServerStarted)
            {
                ItemLifecycle.ServerDeleteContents(gameObject);
            }

            base.OnStopServer();
        }

        /// <summary>/tg/ <c>examine</c>'s "It is carrying:".</summary>
        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            string carried = string.Join(", ", Carried.GroupBy(item => item.Name)
                .Select(kind => kind.Count() > 1 ? $"{kind.Key} ×{kind.Count()}" : kind.Key));
            if (carried.Length > 0)
            {
                sections.Add(new ExamineSection(
                    ExamineText.Get(ExamineDeviceKeys.JanitorialCart, ExamineDeviceKeys.JanitorialCartFallback, carried), ExamineBand.Close));
            }
        }

        /// <summary>Server: puts <paramref name="item"/> from a hand in its place, or says why not.</summary>
        public void ServerStore(Item item, NetworkObject actor)
        {
            CartSlot slot = IsServerInitialized ? SlotFor(item) : null;
            if (slot == null)
            {
                return;
            }

            if (slot.IsFull)
            {
                Warn(ActionMessageKeys.CartAlreadyHas, actor, item.NetworkObject);
                return;
            }

            if (SingleSlotOps.Insert(slot.Container, item))
            {
                StorageAudio.ServerPlayRustle(null, slot.Container);
            }
        }

        /// <summary>Server: tips the bucket out over the floor under the cart. What the floor can't take stays in it.</summary>
        public void ServerDump()
        {
            if (IsServerInitialized && !Bucket.IsEmpty && SubSystems.TryGet(out FloorLiquidSubSystem liquids))
            {
                liquids.Moves.PourOut(transform.position, Bucket, Bucket.LooseVolumeMl);
                CleaningSounds.ServerPlay(CleaningSounds.Slosh, transform.position, NetworkObject, 0.6f, 0.85f);
            }
        }

        internal void Warn(string key, NetworkObject actor, NetworkObject about)
        {
            if (IsServerInitialized && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Warn(key, actor, item: about);
            }
        }
    }
}
