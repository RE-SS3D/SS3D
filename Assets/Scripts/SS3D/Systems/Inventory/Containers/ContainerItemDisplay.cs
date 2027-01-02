using Coimbra;
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.Assertions;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// This allows control over the position of displayed items inside the container.
    /// It also allows to define multiple points where items can be displayed inside the container,
    /// and items placed in the container appears at those different points in the order defined. 
    /// Take for example a battery compartment, battery should appear side by side when placed inside the compartment container.
    /// Without this they would pile up in the same spot.
    /// </summary>
    public class ContainerItemDisplay : MonoBehaviour, IItemPresenter
    {
        public AttachedContainer attachedContainer;
        public bool Mirrored;

        /// <summary>
        /// For a display that isn't a hand (the ID slot): the name of the child each item hangs by here, in place of
        /// its hand grip, so the slot can show an item differently from how a hand holds it. An item without that
        /// child hangs by its hand grip.
        /// </summary>
        [Tooltip("Not a hand: items hang by their child of this name (e.g. WornPoint) instead of their hand grip. Empty for hands.")]
        public string ItemPoint;

        /// <summary>
        /// The list of items displayed in the container;
        /// </summary>
        private Item[] _displayedItems;

        public void Awake()
        {
            Assert.IsNotNull(attachedContainer);
            
            _displayedItems = new Item[attachedContainer.Displays.Length];
            attachedContainer.SetPresenter(this);
        }

        private void OnEnable() => SceneRegistry<ContainerItemDisplay>.Register(this);

        private void OnDisable() => SceneRegistry<ContainerItemDisplay>.Unregister(this);

        /// <inheritdoc />
        public bool Shows(Item item) => false;

        /// <inheritdoc />
        public void Present(Item item, AttachedContainer from)
        {
            // Defines the transform of the item to be the first available position.
            int index = -1;
            for (int i = 0; index == -1 && i < attachedContainer.Displays.Length; i++)
            {
                // An item being deleted keeps its holder until its despawn: its slot is free for what replaces it this frame.
                if (_displayedItems[i] == null || _displayedItems[i] == item || _displayedItems[i].Deleting)
                {
                    index = i;
                }
            }

            if (index == -1)
            {
                return;
            }

            Transform display = attachedContainer.Displays[index].transform;
            // Where it lay, if it was not already in a hand.
            bool loose = !TryGetPivot(item, out _);
            item.transform.GetPositionAndRotation(out Vector3 lay, out Quaternion layTurned);
            Transform point = string.IsNullOrEmpty(ItemPoint) ? null : item.transform.Find(ItemPoint);
            if (point != null)
            {
                PlaceAtPoint(item, display, point, false);
            }
            else
            {
                PlaceAtDisplay(item, display, Mirrored);
            }

            _displayedItems[index] = item;

            // Out of storage into a hand, it grows in; picked up, it flies the last bit (a client's presentation; the item's
            // own scale stays).
            if (attachedContainer.Type == ContainerType.Hand && attachedContainer.IsClientInitialized && TryGetPivot(item, out Transform pivot))
            {
                if (ItemStorageHistory.TakeCameFromStorage(item))
                {
                    HeldItemScaleTween.Grow(pivot);
                }
                else if (loose)
                {
                    HeldItemFlyIn.From(pivot, item.transform, lay, layTurned);
                }

                // Already on its way back into storage: it goes again.
                if (ItemStorageHistory.TakeShrink(item, out float contactSeconds))
                {
                    HeldItemScaleTween.ShrinkBy(pivot, contactSeconds);
                }
            }
        }

        /// <summary>
        /// Parent <paramref name="item"/> to <paramref name="display"/> at its grip: the item's
        /// <c>AttachmentPoint</c> (or <c>AttachmentPointAlt</c> when <paramref name="mirrored"/>) lands exactly on
        /// the display, position and axes, as an item's hold empty meets the hand's hold bone in Eiko's Modeler's
        /// Kit. A mirrored display without an <c>AttachmentPointAlt</c> takes the <c>AttachmentPoint</c> mirrored
        /// (<see cref="MirrorGrip"/>). The grip point is what the item's hold gizmo shows in Prefab mode. Constant hand-local, so the same
        /// whatever pose the hand is in right now (spawn, mid-walk, Harm stance). Also used by the item pose
        /// previews. Documents/architecture/systems/inventory.md.
        /// </summary>
        public static void PlaceAtDisplay(Item item, Transform display, bool mirrored)
        {
            Transform attachmentPoint = item.AttachmentPoint;
            if (mirrored && item.AttachmentPointAlt != null)
            {
                attachmentPoint = item.AttachmentPointAlt;
            }

            PlaceAtPoint(item, display, attachmentPoint, mirrored && attachmentPoint == item.AttachmentPoint);
        }

        /// <summary>Seats a held item again after its grip or its size changed in the hand. Does nothing for one that isn't held.</summary>
        public static void Reseat(Item item)
        {
            if (item == null || item.Container == null || !TryGetPivot(item, out Transform pivot) || pivot.parent == null)
            {
                return;
            }

            bool mirrored = false;
            foreach (ContainerItemDisplay display in SceneRegistry<ContainerItemDisplay>.All)
            {
                if (display.attachedContainer == item.Container)
                {
                    mirrored = display.Mirrored;
                    break;
                }
            }

            PlaceAtDisplay(item, pivot.parent, mirrored);
            pivot.gameObject.Dispose(true);
        }

        /// <summary>
        /// Parent <paramref name="item"/> to <paramref name="display"/> so <paramref name="point"/> (a transform in
        /// the item) lands exactly on it, mirrored (<see cref="MirrorGrip"/>) when <paramref name="mirror"/>.
        /// </summary>
        public static void PlaceAtPoint(Item item, Transform display, Transform point, bool mirror)
        {
            Transform itemTransform = item.transform;
            if (point == null)
            {
                itemTransform.SetParent(display, false);
                itemTransform.localPosition = Vector3.zero;
                itemTransform.localRotation = Quaternion.identity;
                return;
            }

            // Measured before parenting.
            GripInItem(itemTransform, point, mirror, out Vector3 gripPosition, out Quaternion gripRotation);

            GameObject temporaryPoint = new GameObject(PivotName);
            temporaryPoint.transform.SetParent(display, false);
            temporaryPoint.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.Inverse(gripRotation));

            itemTransform.SetParent(temporaryPoint.transform, false);
            itemTransform.localRotation = Quaternion.identity;
            itemTransform.localPosition = -Vector3.Scale(gripPosition, itemTransform.localScale);
        }

        /// <summary>
        /// Where <paramref name="point"/> sits in <paramref name="item"/> (it may be deeper than a direct child),
        /// mirrored (<see cref="MirrorGrip"/>) when <paramref name="mirror"/>: a left hand without a grip of its own holds
        /// the item as the right hand's mirror image.
        /// </summary>
        public static void GripInItem(Transform item, Transform point, bool mirror, out Vector3 position, out Quaternion rotation)
        {
            rotation = Quaternion.Inverse(item.rotation) * point.rotation;
            position = item.InverseTransformPoint(point.position);
            if (mirror)
            {
                MirrorGrip(MirrorsAcrossZ(item), ref position, ref rotation);
            }
        }

        /// <summary>
        /// The left hand's image of a grip: mirrored across the item's X (the hands' sockets mirror across theirs), or, for an
        /// item that is only the same on both sides of its Z (<see cref="Item.MirrorGripAcrossZ"/>), across its Z.
        /// </summary>
        public static void MirrorGrip(bool acrossZ, ref Vector3 position, ref Quaternion rotation)
        {
            position = HoldGuide.MirrorPosition(position);
            rotation = HoldGuide.MirrorRotation(rotation);
            if (acrossZ)
            {
                // Across Z is across X turned half round the item's up.
                Quaternion half = Quaternion.AngleAxis(180f, Vector3.up);
                position = half * position;
                rotation = half * rotation;
            }
        }

        /// <summary><paramref name="item"/> is an item that mirrors its grip across its Z.</summary>
        public static bool MirrorsAcrossZ(Transform item) => item.TryGetComponent(out Item held) && held.MirrorGripAcrossZ;

        /// <summary>The grip pivot a displayed item hangs from, if it has one.</summary>
        public static bool TryGetPivot(Item item, out Transform pivot)
        {
            pivot = item != null ? item.transform.parent : null;
            return pivot != null && pivot.name == PivotName;
        }

        /// <summary>
        /// <paramref name="child"/> hangs from a display for as long as an item is shown there: the item's grip pivot, or an
        /// item without a grip. It goes with the item, so nothing may keep hold of it as part of the body.
        /// </summary>
        public static bool IsDisplayed(Transform child) => child.name == PivotName || child.TryGetComponent(out Item _);

        private const string PivotName = "TempPivotPoint";

        /// <inheritdoc />
        public void Release(Item item, AttachedContainer to)
        {
            int index = -1;
            for (int i = 0; i < attachedContainer.Displays.Length; i++)
            {
                if (_displayedItems[i] == item)
                {
                    index = i;
                    break;
                }
            }

            if (index == -1)
            {
                return;
            }

            Transform display = attachedContainer.Displays[index];
            Transform itemParent = item.transform.parent;
            if (itemParent != null && itemParent != display && itemParent.parent == display)
            {
                // Still on our grip pivot: back to full size, let go of the item and drop the pivot.
                HeldItemScaleTween.Restore(itemParent);
                HeldItemFlyIn.Restore(itemParent);
                item.transform.SetParent(null, true);
                itemParent.gameObject.Dispose(true);
            }
            else if (itemParent == display)
            {
                // Held with no grip of its own (PlaceAtPoint with no point): it hangs from the display itself. Left
                // there, a dropped item stays on the hand bone, physical and in no slot.
                item.transform.SetParent(null, true);
            }
            else
            {
                // Taken off the pivot already (it left this peer's network): only clear away our empty pivots.
                ClearEmptyPivots(display);
            }

            _displayedItems[index] = null;
        }

        private static void ClearEmptyPivots(Transform display)
        {
            for (int i = display.childCount - 1; i >= 0; i--)
            {
                Transform child = display.GetChild(i);
                if (child.name == PivotName && child.childCount == 0)
                {
                    child.gameObject.Dispose(true);
                }
            }
        }
    }
}
