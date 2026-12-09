using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Dragging
{
    /// <summary>
    /// Interaction used to drag heavy stuff around the map.
    /// </summary>
    public class DragInteraction : IInteraction, IGrabInteraction, IClientInteractionSource
    {
        /// <summary>
        /// The target that offered this interaction. The radial menu names every petal from one event aimed at the
        /// object's first interaction target, which for a locker is <c>Locker</c> (no <c>IGameObjectProvider</c>), so the
        /// target can't be read back from the event.
        /// </summary>
        private readonly IDragTarget _target;

        public DragInteraction(IDragTarget target = null)
        {
            _target = target;
        }

        private IDragTarget ResolveTarget(InteractionEvent interactionEvent) =>
            _target ?? interactionEvent?.Target?.GetGameObject()?.GetComponent<IDragTarget>();

        public string Name;
        public Sprite Icon;
        /// <summary>
        /// If the interaction should be range limited
        /// </summary>
        public bool RangeCheck { get; set; } = true;

        /// <summary>If the target must lie in the start cone in front of the dragger (the console turns this off).</summary>
        public bool ConeCheck { get; set; } = true;

        public string GetName(InteractionEvent interactionEvent)
        {
            IDragTarget target = ResolveTarget(interactionEvent);
            return target == null ? null : target.Dragged ? "Drop" : "Drag";
        }

        /// <summary>The wire name: the Ctrl+click shortcut finds the drag entry by it.</summary>
        public const string GenericName = "Drag";

        public string GetGenericName() => GenericName;

        public Sprite GetIcon(InteractionEvent interactionEvent)
        {
            return Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Discard);
        }

        /// <summary>
        /// Starting needs an empty hand (Decision 10), range, the target in front (<see cref="IDragTarget.IsInStartCone"/>)
        /// and the target's own rules. Letting go of your own drag needs none of them.
        /// </summary>
        public bool CanInteract(InteractionEvent interactionEvent)
        {
            if (interactionEvent.Source is not Hand hand)
            {
                return false;
            }

            IDragTarget target = ResolveTarget(interactionEvent);
            Entity entity = hand.GetComponentInParent<Entity>();
            if (target == null || entity == null)
            {
                return false;
            }

            if (target.Dragged)
            {
                return target.DraggerObject == entity.NetworkObject;
            }

            if (RangeCheck && !InteractionExtensions.RangeCheck(interactionEvent))
            {
                return false;
            }

            return hand.IsEmpty() && (!ConeCheck || target.IsInStartCone(entity.transform)) && target.CanBeDraggedBy(entity.transform);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            IDragTarget target = ResolveTarget(interactionEvent);
            if (target == null)
            {
                return false;
            }

            Transform dragger = interactionEvent.Source.GetComponentInParent<Entity>().transform;
            // The controller reads the drag from the target's replicated dragger (DragRegistry), so a remote client's
            // drag starts when the SyncVar arrives and ends when the target goes away.
            HandSide hand = interactionEvent.Source is Hand source ? source.Side : HandSide.Right;
            target.ServerSetDrag(!target.Dragged, dragger, hand);
            return false;
        }
    }

    /// <summary>
    /// The drag entry of a loose item: on the menu and on Ctrl + click, but never what a plain click runs
    /// (<see cref="IMenuOnlyInteraction"/>, <see cref="InteractionPipeline.DefaultIndex"/>). A plain click runs the first
    /// viable entry, and Pick up (priority 30) is first only while it is viable: an item too heavy to lift, or out of the
    /// grab's reach but within the drag's, would otherwise be dragged by a plain click (owner hand test 2026-12-05: "sometimes the
    /// player starts dragging an item without Ctrl"). Furniture and bodies keep <see cref="DragInteraction"/>, which a
    /// click can run when it is all they have.
    /// </summary>
    public sealed class MenuOnlyDragInteraction : DragInteraction, IMenuOnlyInteraction
    {
        public MenuOnlyDragInteraction(IDragTarget target) : base(target)
        {
        }
    }
}