using FishNet.Object;
using SS3D.Data.Generated;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Chemistry
{
    /// <summary>What a pill's verbs say. Keys in the Examine table's <c>action.</c> range, as <see cref="PourLines"/>'s.</summary>
    public static class PillLines
    {
        public const string Trying = "action.pill_trying";
        public const string Swallowed = "action.pill_swallowed";
        public const string Given = "action.pill_given";
        public const string StomachFull = "action.pill_stomach_full";
        public const string Dissolved = "action.pill_dissolved";
        public const string NoRoom = "action.pill_no_room";
    }

    /// <summary>
    /// Swallows the held pill, or gives it to someone else after <see cref="OtherSeconds"/>, warned as it starts and cancelled if
    /// either of you moves, as an injection is. The unconscious can be given one, the dead can't. All of it goes down or none.
    /// </summary>
    /// <remarks>Redeclares <see cref="IInteraction"/> so <see cref="Priority"/> reaches interface dispatch.</remarks>
    public sealed class SwallowPillInteraction : DelayedInteraction, IInteraction, INarratedInteraction
    {
        /// <summary>/tg/'s <c>CHEM_INTERACT_DELAY(3 SECONDS)</c>.</summary>
        public const float OtherSeconds = 3f;

        private const byte Close = 1;
        private const byte TargetOnly = 2;

        private InteractionNarration? _line;
        private Transform _otherBody;
        private Vector3 _otherBodyStart;

        public SwallowPillInteraction(float delaySeconds)
        {
            Delay = delaySeconds;
            CheckInterval = 0.25f;
        }

        public int Priority => 40;

        public override string GetName(InteractionEvent interactionEvent) => Delay > 0f ? "Give pill" : "Swallow";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Eat);

        /// <summary>The body it would go into: the one targeted, or the holder's when the target is the pill in their hand.</summary>
        public static bool TryGetBody(InteractionEvent interactionEvent, out IIngestor body, out bool self)
        {
            IIngestor own = interactionEvent.Source.GetActorComponent<IIngestor>();
            body = null;
            self = false;
            if (HeldVessel.TryGetHeldTarget(interactionEvent, out _))
            {
                body = own;
            }
            else if (interactionEvent.Target is IGameObjectProvider provider && provider.GameObject != null
                     && provider.GameObject.GetComponentInParent<SubstanceContainer>() == null)
            {
                body = provider.GameObject.GetComponentInParent<IIngestor>();
            }

            self = body != null && ReferenceEquals(body, own);
            return body != null;
        }

        public override bool CanInteract(InteractionEvent interactionEvent)
        {
            return TryGetPill(interactionEvent, out _) && TryGetBody(interactionEvent, out IIngestor body, out _) && body.CanSwallow
                   && (HeldVessel.TryGetHeldTarget(interactionEvent, out _) || InteractionExtensions.RangeCheck(interactionEvent))
                   && !OtherBodyMoved();
        }

        protected override DelayedCancelReason ResolveCannotInteractReason(InteractionEvent interactionEvent) =>
            OtherBodyMoved() ? DelayedCancelReason.Moved : DelayedCancelReason.Interrupted;

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _line = null;
            _otherBody = null;
            if (Delay > 0f && TryGetBody(interactionEvent, out IIngestor body, out _) && body is Component component
                && TryGetPill(interactionEvent, out Pill pill))
            {
                _otherBody = component.transform;
                _otherBodyStart = _otherBody.position;
                _line = Line(interactionEvent, PillLines.Trying, TargetOnly, InteractionNarration.TargetOf(interactionEvent), pill);
            }

            return base.Start(interactionEvent, reference);
        }

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (!TryGetPill(interactionEvent, out Pill pill) || !TryGetBody(interactionEvent, out IIngestor body, out bool self) || !body.CanSwallow)
            {
                return;
            }

            NetworkObject actor = InteractionNarration.ActorOf(interactionEvent);
            if (ServerSwallow(pill, body))
            {
                _line = self
                    ? Line(interactionEvent, PillLines.Swallowed, TargetOnly, actor, pill)
                    : Line(interactionEvent, PillLines.Given, Close, InteractionNarration.TargetOf(interactionEvent), pill);
            }
            else
            {
                _line = Line(interactionEvent, PillLines.StomachFull, TargetOnly, actor, pill);
            }

            InteractionNarration.TryRaise(this, interactionEvent);
            _line = null;
            if (pill.Dose.IsEmpty)
            {
                ItemLifecycle.ServerDelete(pill.GetComponent<Item>());
            }
        }

        /// <summary>Server: the whole dose into <paramref name="body"/>'s stomach; false, and nothing moves, without room for it.</summary>
        public static bool ServerSwallow(Pill pill, IIngestor body)
        {
            float dose = pill.Dose.CurrentVolumeMl;
            return body.StomachRoomMl + SubstanceConstants.VolumeEpsilonMl >= dose
                && (dose <= SubstanceConstants.VolumeEpsilonMl || body.ServerIngestFrom(pill.Dose, dose) > 0f);
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
        {
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = _line ?? default;
            return _line.HasValue;
        }

        internal static bool TryGetPill(InteractionEvent interactionEvent, out Pill pill)
        {
            pill = null;
            return HeldVessel.TryGetSource(interactionEvent, out SubstanceContainer held) && held.TryGetComponent(out pill);
        }

        private bool OtherBodyMoved() =>
            HasStarted && _otherBody != null && !InteractionExtensions.CharacterMoveCheck(_otherBodyStart, _otherBody.position);

        private static InteractionNarration Line(InteractionEvent interactionEvent, string key, byte level, NetworkObject about, Pill pill) =>
            new(key, level, InteractionNarration.ActorOf(interactionEvent), about, pill.Dose.NetworkObject, float.NaN);
    }

    /// <summary>Drops the held pill in an open vessel that has liquid in it and room for the dose (/tg/ <c>pill.dm</c> <c>interact_with_atom</c>).</summary>
    public sealed class DissolvePillInteraction : IInteraction, INarratedInteraction
    {
        private InteractionNarration? _line;

        public int Priority => 40;

        public string GetName(InteractionEvent interactionEvent) => "Dissolve in";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Transfer);

        public bool CanInteract(InteractionEvent interactionEvent) =>
            SwallowPillInteraction.TryGetPill(interactionEvent, out Pill pill) && TryGetVessel(interactionEvent, out SubstanceContainer vessel)
            && vessel != pill.Dose && HeldVessel.IsUsable(vessel) && vessel.CanTakeIn && vessel.HasLoose
            && !HeldVessel.IsOnAnotherBody(interactionEvent, vessel) && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _line = null;
            if (!SwallowPillInteraction.TryGetPill(interactionEvent, out Pill pill) || !TryGetVessel(interactionEvent, out SubstanceContainer vessel))
            {
                return false;
            }

            bool dissolved = ServerDissolve(pill, vessel);
            _line = PourLines.ToActor(interactionEvent, dissolved ? PillLines.Dissolved : PillLines.NoRoom, vessel.NetworkObject);
            if (dissolved)
            {
                ItemLifecycle.ServerDelete(pill.GetComponent<Item>());
            }

            return false;
        }

        /// <summary>Server: the whole dose into <paramref name="vessel"/>; false, and nothing moves, without room for it.</summary>
        public static bool ServerDissolve(Pill pill, SubstanceContainer vessel)
        {
            float dose = pill.Dose.CurrentVolumeMl;
            if (!vessel.CanTakeIn || !vessel.HasLoose || vessel.RemainingVolumeMl + SubstanceConstants.VolumeEpsilonMl < dose)
            {
                return false;
            }

            pill.Dose.TransferVolume(vessel, dose);
            return pill.Dose.IsEmpty;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = _line ?? default;
            return _line.HasValue;
        }

        private static bool TryGetVessel(InteractionEvent interactionEvent, out SubstanceContainer vessel)
        {
            vessel = interactionEvent.Target is IGameObjectProvider target && target.GameObject != null
                ? target.GameObject.GetComponent<SubstanceContainer>()
                : null;
            return vessel != null;
        }
    }
}
