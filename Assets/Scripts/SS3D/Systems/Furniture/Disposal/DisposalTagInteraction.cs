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
    /// <summary>A destination tagger on anything wrapped sets its tag (/tg/ <c>delivery/item_interaction</c>).</summary>
    internal sealed class DisposalTagInteraction : IInteraction
    {
        private readonly IDisposalDelivery _parcel;

        public DisposalTagInteraction(IDisposalDelivery parcel) => _parcel = parcel;

        public int Priority => 35;

        public string GetName(InteractionEvent interactionEvent) => "Tag parcel";

        public string GetGenericName() => "Tag parcel";

        public Sprite GetIcon(InteractionEvent interactionEvent) =>
            Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Dispose);

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _parcel is Object thing && thing != null && InteractionExtensions.RangeCheck(interactionEvent)
            && Tagger(interactionEvent) != null;

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            DestinationTagger tagger = Tagger(interactionEvent);
            if (tagger == null || _parcel is not Object tagged || tagged == null)
            {
                return false;
            }

            // /tg/: a parcel already bound there takes no notice.
            if (_parcel.Destination == tagger.Destination)
            {
                return false;
            }

            _parcel.ServerSetDestination(tagger.Destination);
            DisposalEffects.Play(DisposalAudioTrackIds.TaggerBeep, _parcel.NetworkObject.transform.position);
            NetworkObject actor = DisposalActor.Of(interactionEvent);
            if (actor != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Tell(ActionMessageKeys.DisposalTagShown, actor,
                    DisposalDestinations.NameOf(tagger.Destination).ToUpperInvariant());
            }

            return false;
        }

        private static DestinationTagger Tagger(InteractionEvent interactionEvent)
        {
            Item held = HeldItems.GetHeldItem(interactionEvent);
            return held != null && held.TryGetComponent(out DestinationTagger tagger) ? tagger : null;
        }
    }
}
