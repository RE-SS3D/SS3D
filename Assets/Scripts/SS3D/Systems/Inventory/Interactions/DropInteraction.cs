#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Data;
using System;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Inventory.Containers;
using SS3D.Utils;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Interactions
{
    // a drop interaction is when we remove an item from the hand
    [Serializable]
    public class DropInteraction : IInteraction, IPlaceInteraction, IClientInteractionSource
    {
        public string Name;
        public Sprite Icon;
        /// <summary>
        /// The maximum angle of surface the item will allow being dropped on
        /// </summary>
        private float _maxSurfaceAngle = 10;

        /// <summary>
        /// Only raycast the default layer for seeing if we are vision blocked. Resolved on first use, because
        /// <see cref="LayerMask.GetMask"/> can't run in a static field initializer.
        /// </summary>
        private static int _defaultMask = -1;

        private static int DefaultMask => _defaultMask >= 0 ? _defaultMask : _defaultMask = LayerMask.GetMask("Default");

        /// <summary>How far the eye's LOS hit may land from the clicked point. Exact today; #192 / plan Q5 may add slack.</summary>
        public const float LineOfSightTolerance = 0.1f;

        /// <summary>
        /// Distance from <paramref name="point"/> to where a ray from <paramref name="viewOrigin"/> toward it first hits
        /// the Default layer; infinity when it hits nothing. Also used by the server's rejection diagnostics (P1.9).
        /// </summary>
        public static float LineOfSightMiss(Vector3 viewOrigin, Vector3 point)
        {
            Vector3 direction = (point - viewOrigin).normalized;
            if (!LineOfSight.TryGetFirstHit(viewOrigin, direction, Mathf.Infinity, DefaultMask, out RaycastHit hit))
            {
                return float.PositiveInfinity;
            }

            return Vector3.Distance(point, hit.point);
        }

        /// <summary>
        /// The drop for a click at the point of <paramref name="interactionEvent"/>: a plain click puts the item down on a table
        /// or anything else raised, but on the floor it is only in the menu (owner, 2026-12-25: a stray click dropped what was
        /// held). An open vessel is the exception (<see cref="IPutDownByClick"/>): cups and buckets are set down on the floor all the time. The drop
        /// key and dragging the item out of its slot still put anything anywhere.
        /// </summary>
        public static DropInteraction For(InteractionEvent interactionEvent)
        {
            Entity entity = interactionEvent?.Source?.GetRootSource() is Hand hand ? hand.GetComponentInParent<Entity>() : null;
            bool onFloor = entity != null && interactionEvent.HasPoint
                && DragPlaceRules.IsOnFloor(interactionEvent.Point.y, entity.transform.position.y);
            bool byClick = interactionEvent?.Source is Item item && item.TryGetComponent(out IPutDownByClick held) && held.PutDownByClick;
            return onFloor && !byClick ? new MenuOnlyDropInteraction() : new DropInteraction();
        }

        public int Priority => 5;

        /// <summary>One id for both drops: the server may see the point on the other side of the floor's tolerance.</summary>
        public InteractionId Id => InteractionId.Of<DropInteraction>();

        public InteractionClip Clip => InteractionClip.PutDown;

        public string GetName(InteractionEvent interactionEvent)
        {
            return "Drop";
        }

        public Sprite GetIcon(InteractionEvent interactionEvent)
        {
            return Icon ? Icon : Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Discard);
        }

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            // If item is not in hand return false
            if (interactionEvent.Source.GetRootSource() is not Hand hand)
            {
                return false;
            }

            // The item must still be in that hand: a drop waits for its animation's contact frame, and the item can leave
            // the hand meanwhile while its Source still names the hand.
            if (!IsStillHeld(interactionEvent.Source, hand))
            {
                return false;
            }

            // The body holding it, from the hand: a held item can be an entity of its own (a severed head, which can
            // carry a mind) with no view point, and the source is the item.
            Entity entity = hand.GetComponentInParent<Entity>();

            if (!entity || !entity.ViewPoint)
            {
                return false;
            }

            if (!interactionEvent.HasPoint)
            {
                return false;
            }

            // Confirm the entity's ViewPoint can see the drop point: the LOS hit must land near the clicked point,
            // because interaction rays are cast from the camera, not from the view point.
            if (LineOfSightMiss(entity.ViewPoint.transform.position, interactionEvent.Point) > LineOfSightTolerance)
            {
                return false;
            }

            // Consider if the surface is facing up
            float angle = Vector3.Angle(interactionEvent.Normal, Vector3.up);

            if (angle > _maxSurfaceAngle || DropRules.IsOnWall(interactionEvent.Point, entity.transform.position.y))
            {
                return false;
            }

            if (interactionEvent.Source.GetRootSource() is not Hand)
            {
                return false;
            }

            return InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            // Face entity yaw while keeping the prefab's authored rest pitch/roll (side-lying guns/tools).
            if (interactionEvent.Source.GetRootSource() is not Hand hand || !IsStillHeld(interactionEvent.Source, hand))
            {
                return false;
            }

            Entity entity = hand.GetComponentInParent<Entity>();
            Quaternion rotation = ItemPlacement.WorldRotation(hand.ItemInHand, entity.transform.eulerAngles.y);
            hand.PlaceHeldItemOutOfHand(interactionEvent.Point, rotation);

            return false;
        }

        private static bool IsStillHeld(IInteractionSource source, Hand hand)
        {
            Item held = hand.ItemInHand;
            return held != null && (source is not Item item || item == held);
        }
    }

    /// <summary>The drop on the floor, which a plain click never runs (<see cref="DropInteraction.For"/>).</summary>
    [Serializable]
    public sealed class MenuOnlyDropInteraction : DropInteraction, IMenuOnlyInteraction
    {
    }
}