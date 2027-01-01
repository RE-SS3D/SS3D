using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// Drinks a gulp from the vessel in your hand into your stomach (chemistry §9; /tg/'s <c>_cup.dm</c> <c>try_drink</c>,
    /// <c>gulp_size</c>): yourself only, from an open vessel you hold, of what pours; no more than the stomach has room for.
    /// Unknown contents are still drinkable (chemistry §7), and a hot drink doesn't burn (owner g). Below the pour amount step,
    /// so a press of the use key steps a vessel with amounts and drinks only from one with a single amount (an opened can);
    /// held, the key drinks gulp after gulp from either.
    /// </summary>
    public sealed class DrinkInteraction : IInteraction, INarratedInteraction, IHoldRepeatInteraction
    {
        private string _line;
        private SubstanceContainer _vessel;
        private float _drunk;

        public int Priority => 20;

        /// <summary>/tg/'s <c>loop_drink</c>: a gulp every 1.25 seconds.</summary>
        public float RepeatSeconds => 1.25f;

        public InteractionClip Clip => InteractionClip.Drink;

        public string GetName(InteractionEvent interactionEvent) => "Drink";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Eat);

        public DrinkInteraction(SubstanceContainer vessel) => _vessel = vessel;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            return interactionEvent.TryGetHeldTarget(out SubstanceContainer vessel) && HeldVessel.IsUsable(vessel)
                   && vessel.Drinkable && vessel.CanGiveOut && vessel.HasLoose
                   && interactionEvent.Source.GetActorComponent<IIngestor>() != null;
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _line = null;
            IIngestor body = interactionEvent.Source.GetActorComponent<IIngestor>();
            if (body == null || !interactionEvent.TryGetHeldTarget(out SubstanceContainer vessel))
            {
                return false;
            }

            _vessel = vessel;
            if (!vessel.IsOpen)
            {
                _line = PourLines.IsSealed;
                return false;
            }

            if (!vessel.HasLoose)
            {
                _line = vessel.IsEmpty ? PourLines.IsEmpty : PourLines.IsFrozen;
                return false;
            }

            _drunk = body.ServerIngestFrom(vessel, vessel.DrinkGulpMl);
            _line = _drunk > SubstanceConstants.VolumeEpsilonMl ? PourLines.Drank : PourLines.StomachFull;
            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = default;
            if (_line == null || _vessel == null)
            {
                return false;
            }

            narration = PourLines.ToActor(interactionEvent, _line, _vessel.NetworkObject, _line == PourLines.Drank ? _drunk : float.NaN);
            return true;
        }
    }

    /// <summary>
    /// Opens a sealed vessel in your hand, for good (/tg/'s <c>soda.dm</c> <c>open_soda</c>): a can's tab. The use key's verb on a
    /// sealed can; opened canned air then vents through the boil-off any open vessel has. The body plays the open-can gesture
    /// (<see cref="InteractionClip.OpenCan"/>).
    /// </summary>
    public sealed class OpenSealInteraction : IInteraction, INarratedInteraction
    {
        private SubstanceContainer _opened;

        public int Priority => 60;

        public InteractionClip Clip => InteractionClip.OpenCan;

        public string GetName(InteractionEvent interactionEvent) => "Open";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Open;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            interactionEvent.TryGetHeldTarget(out SubstanceContainer vessel) && HeldVessel.IsUsable(vessel) && !vessel.IsOpen;

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _opened = null;
            if (interactionEvent.TryGetHeldTarget(out SubstanceContainer vessel) && !vessel.IsOpen)
            {
                vessel.ServerOpen();
                VesselAudio.ServerPlayCanOpen(vessel.transform.position);
                _opened = vessel;
            }

            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = default;
            if (_opened == null)
            {
                return false;
            }

            narration = PourLines.ToActor(interactionEvent, PourLines.Opened, _opened.NetworkObject);
            return true;
        }
    }
}
