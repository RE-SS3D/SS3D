using FishNet.Object;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>A multitool on an outlet steps its throw distance (/tg/ <c>outlet/multitool_act</c>).</summary>
    public sealed class DisposalOutletAdjustInteraction : IInteraction
    {
        private readonly DisposalOutlet _outlet;

        public DisposalOutletAdjustInteraction(DisposalOutlet outlet)
        {
            _outlet = outlet;
        }

        public string GetName(InteractionEvent interactionEvent) => "Adjust ejection force";

        public string GetGenericName() => "Adjust ejection force";

        public Sprite GetIcon(InteractionEvent interactionEvent) =>
            Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Dispose);

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            if (_outlet == null || !InteractionExtensions.RangeCheck(interactionEvent))
            {
                return false;
            }

            Item held = HeldItems.GetHeldItem(interactionEvent);
            return held != null && held.Asset != null && held.Asset.Id == Items.Multitool;
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (!CanInteract(interactionEvent))
            {
                return false;
            }

            _outlet.ServerCycleThrow();
            NetworkObject actor = DisposalActor.Of(interactionEvent);
            if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(ActionMessageKeys.DisposalOutletAdjusted, actor, _outlet.GetComponent<NetworkObject>(), null,
                    ActionVisibility.TargetOnly);
            }

            return false;
        }
    }
}
