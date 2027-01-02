using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Construction;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>Empty hand on a MULEbot, from its menu: locks or unlocks its controls with the ID its user carries.</summary>
    public sealed class MuleLockInteraction : IUseInteraction
    {
        private readonly MuleControls _mule;

        public MuleLockInteraction(MuleControls mule)
        {
            _mule = mule;
        }

        public int Priority => 10;

        public string GetName(InteractionEvent interactionEvent) => _mule.IsLocked ? "Unlock controls" : "Lock controls";

        public Sprite GetIcon(InteractionEvent interactionEvent) =>
            InteractionIconLookup.Get(_mule.IsLocked ? InteractionIcons.Unlock : InteractionIcons.Lock);

        // The ID check needs the server's records, so it waits for Start.
        public bool CanInteract(InteractionEvent interactionEvent) =>
            _mule != null && _mule.IsWhole && interactionEvent.Source is Hand hand && hand.IsEmpty()
            && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (CanInteract(interactionEvent))
            {
                _mule.ServerToggleLock(interactionEvent.Source.GetComponentInParent<HumanInventory>());
            }

            return false;
        }
    }

    /// <summary>A click on a MULEbot while dragging something puts that on its bed (/tg/ <c>mouse_drop_receive</c>).</summary>
    public sealed class MuleLoadInteraction : IInteraction
    {
        private readonly MuleControls _mule;

        public MuleLoadInteraction(MuleControls mule)
        {
            _mule = mule;
        }

        /// <summary>Over its screen (60): with a crate in tow a click means loading it.</summary>
        public int Priority => 65;

        public string GetName(InteractionEvent interactionEvent) => "Load";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Take);

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _mule != null && _mule.IsWhole && !_mule.Load.IsLoaded && DraggedBy(interactionEvent) != null
            && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (CanInteract(interactionEvent))
            {
                _mule.ServerLoad(DraggedBy(interactionEvent));
            }

            return false;
        }

        /// <summary>What the body behind the hand drags, or null.</summary>
        private static GameObject DraggedBy(InteractionEvent interactionEvent)
        {
            Entity body = interactionEvent?.Source is Hand hand ? hand.GetComponentInParent<Entity>() : null;
            return body != null && DragRegistry.TryGetTarget(body.NetworkObject, out object held) && held is IDragTarget target
                ? target.GetGameObject()
                : null;
        }
    }

    /// <summary>A crowbar takes the cell out of an open MULEbot, into the other hand.</summary>
    public sealed class PryMuleCellInteraction : IToolInteraction
    {
        private readonly MuleCell _cell;

        public PryMuleCellInteraction(MuleCell cell)
        {
            _cell = cell;
        }

        public int Priority => 65;

        public string GetName(InteractionEvent interactionEvent) => "Remove power cell";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Take);

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _cell != null && _cell.ReleasesCell && ConstructionTool.Is(interactionEvent?.Source as Item, ConstructionToolKind.Crowbar)
            && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (CanInteract(interactionEvent))
            {
                _cell.ServerPryOut(interactionEvent.Source.GetComponentInParent<Hands>()?.SelectedHand);
            }

            return false;
        }
    }
}
