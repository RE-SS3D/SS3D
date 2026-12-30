using FishNet.Object;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Restraints;
using UnityEngine;

namespace SS3D.Systems.Entities.Grabbing
{
    /// <summary>
    /// The hold on a dragged person (main-hud.md §7): what the drag's grip (<see cref="GrabGrip"/>) does to the two of them, and the
    /// server's changes to it. <see cref="BodyDraggable"/> owns one, as it does the shove's side of a body, and the drag's own end
    /// rules end a hold too. The static questions are asked on every peer, of the replicated grip.
    /// </summary>
    public sealed class BodyGrab
    {
        /// <summary>A second Ctrl + click waits this long for the server to answer the first, seconds: refused, it would clear the first one's ring.</summary>
        private const float AskAgainSeconds = GrabRules.HoldSeconds + 0.25f;

        /// <summary>... and this long while the first is still running: a choke takes longer than a hold.</summary>
        private const float RunningSeconds = GrabRules.ChokeSeconds + 0.25f;

        private readonly BodyDraggable _body;
        private float _askedAt = float.NegativeInfinity;

        /// <summary>Server: what the choke does to this body, while there is one.</summary>
        private ChokeModifier _choke;

        public BodyGrab(BodyDraggable body) => _body = body;

        /// <summary><see cref="GrabStage.Drag"/> too for a body nobody drags.</summary>
        public GrabStage Stage => _body.Dragged ? _body.Grip.Stage : GrabStage.Drag;

        public bool IsStruggling => _body.Dragged && _body.Grip.Struggling;

        /// <summary>Server: how many times the grip was knocked loose, so a tightening under way knows it was.</summary>
        internal int Loosenings { get; private set; }

        /// <summary>
        /// Awake, off the floor or crawling on it, and with free wrists: someone stunned or cuffed can't get out of a hold, and
        /// someone cuffed works at the cuffs instead (/tg/ <c>resist_grab</c>).
        /// </summary>
        public bool CanResist => Stage != GrabStage.Drag && !BodyRestraint.Holds(_body)
            && (!_body.TryGetComponent(out HumanHealthController health)
                || (health.Snapshot.State != HealthState.Dead && health.Snapshot.IsConscious))
            && (!_body.TryGetComponent(out Ragdoll ragdoll) || !ragdoll.IsKnockedDown);

        /// <summary>Whether <paramref name="body"/>, a component on a body's root, is held: past a plain drag.</summary>
        public static bool IsHeld(Component body) => StageOn(body) != GrabStage.Drag;

        /// <summary>How tightly <paramref name="body"/>, a component on a body's root, is held; <see cref="GrabStage.Drag"/> when it isn't.</summary>
        public static GrabStage StageOn(Component body) => body != null && body.TryGetComponent(out BodyDraggable draggable)
            ? draggable.Grab.Stage
            : GrabStage.Drag;

        /// <summary>Whether that body's hands do nothing because someone holds it or it is cuffed.</summary>
        public static bool HandsBound(Component body) => BodyRestraint.Holds(body) || IsHeld(body);

        /// <summary>How tightly <paramref name="holder"/> holds whoever it drags.</summary>
        public static GrabStage StageHeldBy(NetworkObject holder) => TryGetHeld(holder, out BodyDraggable held) ? held.Grab.Stage : GrabStage.Drag;

        /// <summary>The holder's pace against a walk.</summary>
        public static float PaceOf(NetworkObject holder) => GrabRules.PaceAt(StageHeldBy(holder));

        /// <summary>The body on the other side of the hold <paramref name="body"/> is in, whichever of the two it is, or null.</summary>
        public static GameObject PartnerOf(NetworkBehaviour body)
        {
            if (TryGetHeld(body.NetworkObject, out BodyDraggable held))
            {
                return held.Grab.Stage != GrabStage.Drag ? held.gameObject : null;
            }

            return IsHeld(body) && body.TryGetComponent(out BodyDraggable own) ? own.DraggerObject.gameObject : null;
        }

        /// <summary>Server: <paramref name="holder"/> was shoved, so what it holds is only dragged again (/tg/ <c>shove</c>).</summary>
        public static void ServerLoosenGripOf(NetworkBehaviour holder)
        {
            if (holder.IsServerInitialized && TryGetHeld(holder.NetworkObject, out BodyDraggable held))
            {
                held.Grab.ServerLoosen();
            }
        }

        /// <summary>
        /// <paramref name="others"/>, with tightening the grip for whoever drags this body and getting out of it for the one held.
        /// New ones each time, as a timed step remembers where it began.
        /// </summary>
        public IInteraction[] AddInteractions(IInteraction[] others, InteractionEvent interactionEvent)
        {
            if (!_body.Dragged)
            {
                return others;
            }

            Entity asking = interactionEvent.Source?.GetActorComponent<Entity>();
            if (asking == null)
            {
                return others;
            }

            if (asking.NetworkObject == _body.NetworkObject)
            {
                return Stage != GrabStage.Drag ? With(others, new ResistGrabInteraction(_body)) : others;
            }

            return asking.NetworkObject == _body.DraggerObject && MayTighten(asking, out GrabStage next)
                ? With(others, new TightenGrabInteraction(_body, next))
                : others;
        }

        /// <summary>
        /// What <paramref name="holder"/>'s next click on them tightens the grip to, by the intent it is in. The server reads the
        /// intent it was told, never the click's.
        /// </summary>
        internal bool MayTighten(Component holder, out GrabStage next)
        {
            return GrabRules.TryTighten(Stage, MeansHarm(holder), out next);
        }

        internal static bool MeansHarm(Component holder) =>
            holder.TryGetComponent(out InteractionController interactions) && interactions.CurrentIntent == IntentType.Harm;

        /// <summary>Owner of the holder: may its click ask the server to tighten now? False while an earlier one is unanswered or running.</summary>
        /// <param name="active">The holder's last interaction has not ended. Not enough alone: an instant one, as a drag is, stays active too.</param>
        internal bool TakeAsk(bool active)
        {
            if (Time.time < _askedAt + (active && Stage == GrabStage.Hold ? RunningSeconds : AskAgainSeconds))
            {
                return false;
            }

            _askedAt = Time.time;
            return true;
        }

        /// <summary>Server: the grip closes to <paramref name="stage"/>. Someone in a seat is pulled out of it.</summary>
        public void ServerTighten(GrabStage stage)
        {
            if (!_body.IsServerInitialized || !_body.Dragged)
            {
                return;
            }

            if (_body.TryGetComponent(out HumanoidBodyStateMachine state))
            {
                state.ServerGetOutOfSeat();
            }

            _body.ServerSetGrip(_body.Grip.At(stage));
            HealthVocalAudio.PlayHelpUp(_body.BodyPosition); // /tg/'s thudswoosh, a grab's sound too
        }

        /// <summary>Server: the dragger or the grip changed, so the choke's effect begins or ends with it.</summary>
        internal void ServerApplyStage()
        {
            bool choked = Stage == GrabStage.Choke;
            if (choked == (_choke != null) || !_body.TryGetComponent(out HumanHealthController health))
            {
                return;
            }

            if (choked)
            {
                _choke = new ChokeModifier(health);
                health.RegisterModifier(_choke);
            }
            else
            {
                health.UnregisterModifier(_choke);
                _choke = null;
            }
        }

        /// <summary>Server, while the body is dragged: a choke is meant, so a holder who goes back to help eases it to a hold.</summary>
        internal void ServerWatch()
        {
            if (Stage != GrabStage.Choke || MeansHarm(_body.DraggerObject))
            {
                return;
            }

            InteractionNarration.Raise(new InteractionNarration(GrabLines.Eased, GrabLines.Public, _body.DraggerObject, _body.NetworkObject, null));
            _body.ServerSetGrip(_body.Grip.At(GrabStage.Hold));
        }

        /// <summary>Server: the grip slips to a plain drag, and with it any tightening under way.</summary>
        internal void ServerLoosen()
        {
            if (!_body.IsServerInitialized)
            {
                return;
            }

            Loosenings++;
            if (Stage == GrabStage.Drag)
            {
                return;
            }

            InteractionNarration.Raise(new InteractionNarration(GrabLines.Loosened, GrabLines.Public, _body.DraggerObject,
                _body.NetworkObject, null));
            _body.ServerSetGrip(_body.Grip.At(GrabStage.Drag));
        }

        internal void ServerSetStruggling(bool struggling)
        {
            if (_body.IsServerInitialized && _body.Dragged && _body.Grip.Struggling != struggling)
            {
                _body.ServerSetGrip(_body.Grip.With(struggling));
            }
        }

        internal static bool TryGetHeld(NetworkObject holder, out BodyDraggable held)
        {
            held = DragRegistry.TryGetTarget(holder, out object target) ? target as BodyDraggable : null;
            return held != null;
        }

        private static IInteraction[] With(IInteraction[] others, IInteraction added)
        {
            IInteraction[] all = new IInteraction[others.Length + 1];
            others.CopyTo(all, 0);
            all[others.Length] = added;
            return all;
        }
    }
}
