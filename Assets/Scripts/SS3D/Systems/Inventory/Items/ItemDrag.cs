using System.Collections.Generic;
using FishNet.Object;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// A loose item can be dragged on a rope like furniture: Ctrl+click it, or pick Drag on its menu. It stays an
    /// ordinary rigidbody, <b>dragged on physics</b>: while the rope is taut a pull along the floor
    /// (<see cref="RopeDrag.Pull"/>, every physics step) takes it after its dragger, and gravity, friction and contacts do
    /// the rest, so it slides, bumps into walls and other items and falls off an edge. The rope reels in to a hand's
    /// length so the dragger's arm reaches toward it (<see cref="IDragTarget.ReachedByHand"/>, <c>HumanoidDragHold</c>).
    /// Letting go ends the pull; anything taking it into a hand or container ends the drag, and the container owns its
    /// physics. The dragging hand is reserved like for any other drag (<see cref="DragHands"/>). Items that already carry their own
    /// <c>Draggable</c> (the Syndicate bomb, supply crates) keep that one.
    /// <para>
    /// The <see cref="Item"/> stays the <see cref="IDragTarget"/>, since drag consumers find the target as a component, and
    /// holds the replicated dragger (<see cref="Item.DraggerObject"/>, <see cref="Item.DraggerHand"/>), since FishNet syncs
    /// only a NetworkBehaviour's fields. Its drag members forward here; it calls <see cref="Tick"/> every frame while
    /// <see cref="InProgress"/>, and <see cref="ItemDragPull"/> calls <see cref="Pull"/> every physics step.
    /// </para>
    /// </summary>
    public sealed class ItemDrag
    {
        /// <summary>Server: the rope and its length while dragged; it pulls the rigidbody, it never moves the transform.</summary>
        private readonly RopeDrag _rope = new(onPhysics: true);

        /// <summary>Server: the dragging body's transform.</summary>
        private Transform _dragger;

        /// <summary>The menu entry, built once: outline probes ask on every hover (interactions-framework Pitfalls).</summary>
        private DragInteraction _dragInteraction;

        /// <summary>Another drag target (a <c>Draggable</c>) sits on this object and owns its dragging; unset until asked.</summary>
        private bool? _hasOtherDragTarget;

        /// <summary>
        /// Server: somebody took the item on a rope and it hasn't ended. A plain reference check: every loose item on the
        /// station asks each frame.
        /// </summary>
        public bool InProgress => !ReferenceEquals(_dragger, null);

        /// <summary>In no hand, slot or container, as far as this peer knows.</summary>
        private static bool IsLoose(Item item) => item.Holder.Kind == HolderKind.None;

        private bool HasOtherDragTarget(Item item)
        {
            if (_hasOtherDragTarget == null)
            {
                _hasOtherDragTarget = false;
                foreach (IDragTarget target in item.GetComponents<IDragTarget>())
                {
                    if (!ReferenceEquals(target, item))
                    {
                        _hasOtherDragTarget = true;
                    }
                }
            }

            return _hasOtherDragTarget.Value;
        }

        /// <summary>
        /// Drag on a loose item nobody drags, Drop on your own drag, and nothing otherwise (no greyed entry): the same
        /// offer every drag target makes (<see cref="DragRules.Offer"/>).
        /// </summary>
        public IInteraction CreateInteraction(Item item, InteractionEvent interactionEvent)
        {
            if (HasOtherDragTarget(item))
            {
                return null;
            }

            Entity source = interactionEvent?.Source?.GetActorComponent<Entity>();
            bool draggedBySource = item.Dragged && source != null && item.DraggerObject == source.NetworkObject;
            if (DragRules.Offer(item.Dragged, draggedBySource, IsLoose(item)) == DragOffer.None)
            {
                return null;
            }

            // No start cone: the player picked this very item under the cursor, and a body that faces where it walks
            // would otherwise refuse an item at its side. Reach still counts (range check, start distance).
            return _dragInteraction ??= new MenuOnlyDragInteraction(item) { ConeCheck = false };
        }

        /// <summary>
        /// Whether <paramref name="dragger"/> may start dragging <paramref name="item"/> now. Shared by the menu and the server,
        /// which checks again. A hold (a planted charge, a bolted bomb, the seated disk) replicates, so a client sees it too.
        /// </summary>
        public bool CanBeDraggedBy(Item item, Transform dragger, Rigidbody rigidbody)
        {
            if (dragger == null || HasOtherDragTarget(item))
            {
                return false;
            }

            Transform current = item.Dragged ? item.DraggerObject.transform : null;
            bool draggedByAnother = current != null && current != dragger;
            // Only the server simulates an item, so only it knows one is kinematic for a reason that isn't a hold.
            bool fixedInPlace = item.Anchored
                || (item.IsServerInitialized && !item.Dragged && rigidbody != null && rigidbody.isKinematic);
            return DragRules.MayDragItem(IsLoose(item), fixedInPlace, draggedByAnother)
                && DraggerMayStart(item, dragger)
                && DragRules.IsWithinStartDistance(dragger.position, item.transform.position);
        }

        /// <summary>A body that can act (not Downed, knocked down or dead) and drags nothing else (one drag per body).</summary>
        private static bool DraggerMayStart(Item item, Transform dragger)
        {
            if (dragger.TryGetComponent(out Ragdoll body) && body.Presentation != BodyPresentationState.Locomotion)
            {
                return false;
            }

            return !dragger.TryGetComponent(out NetworkObject draggerObject)
                || !DragRegistry.TryGetTarget(draggerObject, out object held)
                || ReferenceEquals(held, item);
        }

        /// <summary>
        /// Server: <paramref name="dragger"/> takes <paramref name="item"/> on its rope, or lets go with false. Off the server
        /// it does nothing: <c>Item.ServerSetDrag</c>'s <c>[Server]</c> is compiled out of our builds.
        /// </summary>
        public void ServerSetDrag(Item item, bool drag, Transform dragger, HandSide hand, Rigidbody rigidbody)
        {
            if (!item.IsServerInitialized)
            {
                return;
            }

            if (!drag)
            {
                // Only the body dragging it lets go; a second body can't take it over.
                if (item.Dragged && (dragger == null || dragger == _dragger))
                {
                    EndDrag(item);
                }

                return;
            }

            if (item.Dragged || !CanBeDraggedBy(item, dragger, rigidbody))
            {
                return;
            }

            _dragger = dragger;
            _rope.Begin(item.transform, dragger);
            item.DraggerHand = hand;
            item.DraggerObject = dragger.GetComponent<NetworkObject>();
            ItemDragPull.Begin(item, this, rigidbody);
        }

        /// <summary>
        /// Server: ends the drag. The item was never frozen, so there is no physics to give back (a container that took it
        /// owns them).
        /// </summary>
        private void EndDrag(Item item)
        {
            _dragger = null;
            _rope.End();
            item.DraggerObject = null;
        }

        /// <summary>
        /// One server frame of a drag: the rope reels in and watches its dragger, or the drag ends
        /// (<see cref="DragEndReason"/>). Does nothing on a client or while nobody drags the item.
        /// </summary>
        public void Tick(Item item, float seconds)
        {
            if (!InProgress || !item.IsServerInitialized || !item.Dragged)
            {
                return;
            }

            if (!IsLoose(item) || _rope.Advance(item.transform, _dragger, seconds) != DragEndReason.None)
            {
                EndDrag(item);
            }
        }

        /// <summary>
        /// Server: pulls the item along <paramref name="route"/> onto a tile's middle, and keeps the rope long enough to leave
        /// it there until the dragger walks off (<see cref="RopeDrag.Place"/>, <see cref="DragPlaceInteraction"/>).
        /// </summary>
        public void Place(Item item, IReadOnlyList<Vector3> route)
        {
            if (InProgress && item.IsServerInitialized && item.Dragged)
            {
                _rope.Place(item.transform, _dragger, route);
            }
        }

        /// <summary>One physics step: the taut rope pulls the item after its dragger (<see cref="RopeDrag.Pull"/>).</summary>
        public void Pull(Item item, Rigidbody rigidbody)
        {
            if (item.IsServerInitialized && item.Dragged && _dragger != null)
            {
                _rope.Pull(rigidbody, _dragger);
            }
        }
    }
}
