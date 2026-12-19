using FishNet.Object;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// Pours the held vessel's amount into the clicked one (chemistry §3; /tg/'s <c>_cup.dm</c> <c>interact_with_atom</c>):
    /// a plain click with a mug on a bucket. It moves the least of the step, what pours from the held vessel and the target's
    /// room, says how much went, and is offered only while that is more than nothing: the held vessel drainable, open and
    /// holding something that isn't frozen, the target refillable, open and not full.
    /// </summary>
    public sealed class PourIntoInteraction : IInteraction, INarratedInteraction, IHeldItemInteraction
    {
        private string _line;
        private SubstanceContainer _about;
        private float _moved;

        public int Priority => 35;

        public string GetName(InteractionEvent interactionEvent) =>
            !HeldVessel.TryGetSource(interactionEvent, out SubstanceContainer source) ? "Pour into"
            : source.TryGetComponent(out Syringe _) ? PourSteps.InjectName(source.TransferAmountMl)
            : PourSteps.PourIntoName(source.TransferAmountMl);

        public string GetGenericName() => "PourInto";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Transfer);

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            return TryGetPair(interactionEvent, out SubstanceContainer source, out SubstanceContainer target)
                   && source.CanGiveOut && source.HasLoose
                   && target.CanTakeIn && target.RemainingVolumeMl > SubstanceConstants.VolumeEpsilonMl
                   && InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _line = null;
            if (!TryGetPair(interactionEvent, out SubstanceContainer source, out SubstanceContainer target))
            {
                return false;
            }

            // Offered on the client, refused here: the vessels changed in between. Say why.
            _line = PourLines.RefusalFor(source, target, out _about);
            if (_line != null)
            {
                return false;
            }

            _moved = source.TransferVolume(target, source.TransferAmountMl);
            _about = target;
            _line = _moved > SubstanceConstants.VolumeEpsilonMl ? PourLines.PouredInto : PourLines.IsFull;
            if (_moved > SubstanceConstants.VolumeEpsilonMl)
            {
                HandPours.Raise(target);
            }

            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = default;
            if (_line == null || _about == null)
            {
                return false;
            }

            NetworkObject vessel = _about.NetworkObject;
            narration = PourLines.ToActor(interactionEvent, _line, vessel, _line == PourLines.PouredInto ? _moved : float.NaN);
            return true;
        }

        /// <summary>The held vessel and the clicked one: both pour by hand, not the same, and the clicked one not someone else's.</summary>
        internal static bool TryGetPair(InteractionEvent interactionEvent, out SubstanceContainer source, out SubstanceContainer target)
        {
            target = null;
            if (!HeldVessel.TryGetSource(interactionEvent, out source) || !HeldVessel.IsUsable(source)
                || interactionEvent.Target is not IGameObjectProvider provider || provider.GameObject == null)
            {
                return false;
            }

            // The clicked collider may sit under the vessel's GameObject; on the server a tank is its root, the vessel a child.
            target = provider.GameObject.GetComponentInParent<SubstanceContainer>();
            if (target == null)
            {
                target = provider.GameObject.GetComponentInChildren<SubstanceContainer>();
            }

            return HeldVessel.IsUsable(target) && target != source && !HeldVessel.IsOnAnotherBody(interactionEvent, target);
        }
    }
}
