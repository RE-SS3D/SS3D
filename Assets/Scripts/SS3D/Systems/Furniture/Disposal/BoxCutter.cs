using FishNet.Object;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// A box cutter (design disposal.md §4, /tg/ <c>obj/item/boxcutter</c>): it opens a parcel, held or lying, or a wrapped
    /// crate, locker or canister, in a third of the time of tearing it, leaving no shreds and one sheet of wrapper to use
    /// again, which goes straight onto a roll the cutter's other hand holds. A knife otherwise. Its model is the kitchen knife's until it has one; /tg/'s retracting blade waits for that.
    /// </summary>
    public sealed class BoxCutter : MonoBehaviour, IInteractionSourceExtension
    {
        /// <summary>/tg/ <c>0.5 SECONDS</c>.</summary>
        private const float Seconds = 0.5f;

        [SerializeField, Tooltip("The package wrapper, of which a cut saves one sheet.")]
        private ObjectAssetReference _wrapper;

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            foreach (IInteractionTarget target in targets)
            {
                Parcel parcel = target as Parcel;
                FurnitureParcel furniture = target as FurnitureParcel;
                if (parcel == null && furniture == null)
                {
                    continue;
                }

                CutInteraction cut = new(this, parcel, furniture);
                if (cut.CanInteract(context.WithTarget(target)))
                {
                    interactions.Add(new InteractionEntry(target, cut));
                }
            }
        }

        /// <summary>
        /// Server: the sheet that came off whole: onto a roll in <paramref name="actor"/>'s hand with room for it, else on
        /// the floor at <paramref name="at"/>.
        /// </summary>
        private void ServerSaveSheet(NetworkObject actor, Vector3 at)
        {
            if (!SubSystems.TryGet(out ItemSubSystem items))
            {
                return;
            }

            Item sheet = items.SpawnItemAtRest(_wrapper.Id, at, Random.value * 360f);
            if (sheet == null)
            {
                return;
            }

            sheet.SetStackCount(1);
            Hands hands = actor != null ? actor.GetComponentInChildren<Hands>() : null;
            if (hands != null)
            {
                hands.ServerGather(sheet);
            }
        }

        private sealed class CutInteraction : DelayedInteraction, IInteraction
        {
            private readonly BoxCutter _cutter;
            private readonly Parcel _parcel;
            private readonly FurnitureParcel _furniture;

            public CutInteraction(BoxCutter cutter, Parcel parcel, FurnitureParcel furniture)
            {
                _cutter = cutter;
                _parcel = parcel;
                _furniture = furniture;
                Delay = Seconds;
            }

            public int Priority => 45;

            public override string GetName(InteractionEvent interactionEvent) => "Cut open";

            public override string GetGenericName() => "CutOpen";

            public override Sprite GetIcon(InteractionEvent interactionEvent) =>
                Assets.Get<Sprite>(AssetDatabases.InteractionIcons, InteractionIcons.Dispose);

            public override bool CanInteract(InteractionEvent interactionEvent) =>
                _cutter != null && (_parcel != null || (_furniture != null && _furniture.Wrapped && !_furniture.Stowed))
                && InteractionExtensions.RangeCheck(interactionEvent);

            protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
            {
                if (!CanInteract(interactionEvent))
                {
                    return;
                }

                NetworkObject actor = DisposalActor.Of(interactionEvent);
                Vector3 at = DisposalActor.PositionOf(interactionEvent, _cutter.transform.position);
                if (_parcel != null)
                {
                    _parcel.ServerUnwrap(actor, cut: true);
                }
                else
                {
                    _furniture.ServerUnwrap(actor, cut: true);
                }

                _cutter.ServerSaveSheet(actor, at);
            }

            public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
            {
                ReleaseCancelHooks();
            }
        }
    }
}
