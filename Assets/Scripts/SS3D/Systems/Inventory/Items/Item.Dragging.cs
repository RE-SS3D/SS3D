using FishNet.Object;
using FishNet.Object.Synchronizing;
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
    /// </summary>
    public partial class Item : IDragTarget
    {
        /// <summary>The dragging body. Replicated so every peer's <see cref="DragRegistry"/> knows who drags what.</summary>
        private readonly SyncVar<NetworkObject> _draggerObject = new();

        private readonly SyncVar<HandSide> _draggerHand = new();

        /// <summary>Server: the rope and its length while dragged; it pulls the rigidbody, it never moves the transform.</summary>
        private readonly RopeDrag _rope = new(onPhysics: true);

        /// <summary>Server: the dragging body's transform.</summary>
        private Transform _dragger;

        /// <summary>The menu entry, built once: outline probes ask on every hover (interactions-framework Pitfalls).</summary>
        private DragInteraction _dragInteraction;

        /// <summary>Another drag target (a <c>Draggable</c>) sits on this object and owns its dragging; unset until asked.</summary>
        private bool? _hasOtherDragTarget;

        public bool Dragged => _draggerObject.Value != null;

        public NetworkObject DraggerObject => _draggerObject.Value;

        public HandSide DraggerHand => _draggerHand.Value;

        public GameObject GetGameObject() => gameObject;

        public Vector3 FootprintPosition => transform.position;

        public bool ReachedByHand => true;

        /// <summary>In no hand, slot or container, as far as this peer knows.</summary>
        private bool IsLoose => _container.Value == null && LocalHolder == null;

        private bool HasOtherDragTarget
        {
            get
            {
                if (_hasOtherDragTarget == null)
                {
                    _hasOtherDragTarget = false;
                    foreach (IDragTarget target in GetComponents<IDragTarget>())
                    {
                        if (!ReferenceEquals(target, this))
                        {
                            _hasOtherDragTarget = true;
                        }
                    }
                }

                return _hasOtherDragTarget.Value;
            }
        }

        private void AwakeDragging() => _draggerObject.OnChange += OnDraggerObjectChanged;

        private void OnDraggerObjectChanged(NetworkObject previous, NetworkObject next, bool asServer) =>
            DragRegistry.OnDraggerChanged(this, previous, next);

        public override void OnStopNetwork()
        {
            DragRegistry.Forget(this);
            base.OnStopNetwork();
        }

        /// <summary>
        /// Drag on a loose item nobody drags, Drop on your own drag, and nothing otherwise (no greyed entry): the same
        /// offer every drag target makes (<see cref="DragRules.Offer"/>).
        /// </summary>
        private IInteraction CreateDragInteraction(InteractionEvent interactionEvent)
        {
            if (HasOtherDragTarget)
            {
                return null;
            }

            Entity source = interactionEvent?.Source?.GetComponentInParent<Entity>();
            bool draggedBySource = Dragged && source != null && _draggerObject.Value == source.NetworkObject;
            if (DragRules.Offer(Dragged, draggedBySource, IsLoose) == DragOffer.None)
            {
                return null;
            }

            // No start cone: the player picked this very item under the cursor, and a body that faces where it walks
            // would otherwise refuse an item at its side. Reach still counts (range check, start distance).
            return _dragInteraction ??= new MenuOnlyDragInteraction(this) { ConeCheck = false };
        }

        /// <summary>
        /// Whether <paramref name="dragger"/> may start dragging this now. Shared by the menu (a client's guess: it can't
        /// see that an item is fixed in place) and the server, which checks again.
        /// </summary>
        public bool CanBeDraggedBy(Transform dragger)
        {
            if (dragger == null || HasOtherDragTarget)
            {
                return false;
            }

            Transform current = Dragged ? _draggerObject.Value.transform : null;
            bool draggedByAnother = current != null && current != dragger;
            // Only the server simulates an item, so only it knows one is kinematic for some other reason (a planted charge).
            bool fixedInPlace = IsServerInitialized && !Dragged && _rigidbody != null && _rigidbody.isKinematic;
            return DragRules.MayDragItem(IsLoose, fixedInPlace, draggedByAnother)
                && DraggerMayStart(dragger)
                && DragRules.IsWithinStartDistance(dragger.position, transform.position);
        }

        /// <summary>A body that can act (not Downed, knocked down or dead) and drags nothing else (one drag per body).</summary>
        private bool DraggerMayStart(Transform dragger)
        {
            if (dragger.TryGetComponent(out Ragdoll body) && body.Presentation != BodyPresentationState.Locomotion)
            {
                return false;
            }

            return !dragger.TryGetComponent(out NetworkObject draggerObject)
                || !DragRegistry.TryGetTarget(draggerObject, out object held)
                || ReferenceEquals(held, this);
        }

        public bool IsInStartCone(Transform dragger) =>
            dragger != null && DragRules.IsInDragCone(dragger.position, dragger.forward, transform.position);

        [Server]
        public void ServerSetDrag(bool drag, Transform dragger, HandSide hand = HandSide.Right)
        {
            if (!drag)
            {
                // Only the body dragging it lets go; a second body can't take it over.
                if (Dragged && (dragger == null || dragger == _dragger))
                {
                    EndDrag();
                }

                return;
            }

            if (Dragged || !CanBeDraggedBy(dragger))
            {
                return;
            }

            _dragger = dragger;
            _rope.Begin(transform, dragger);
            _draggerHand.Value = hand;
            _draggerObject.Value = dragger.GetComponent<NetworkObject>();
        }

        /// <summary>Ends the drag. The item was never frozen, so there is no physics to give back (a container that took it owns them).</summary>
        [Server]
        private void EndDrag()
        {
            _dragger = null;
            _rope.End();
            _draggerObject.Value = null;
        }

        /// <summary>One server frame of a drag: the rope reels in and watches its dragger, or the drag ends (<see cref="DragEndReason"/>).</summary>
        [Server]
        private void TickDrag(float seconds)
        {
            if (!IsLoose || _rope.Advance(transform, _dragger, seconds) != DragEndReason.None)
            {
                EndDrag();
            }
        }

        /// <summary>One physics step: the taut rope pulls the item after its dragger (<see cref="RopeDrag.Pull"/>).</summary>
        private void FixedUpdate()
        {
            if (IsServerInitialized && Dragged && _dragger != null)
            {
                _rope.Pull(_rigidbody, _dragger);
            }
        }
    }
}
