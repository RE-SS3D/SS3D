using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The step a hug or a pat on the head takes (<see cref="InteractionAnimation.TouchesSomeone"/>). Its clip reaches someone right
    /// in front (<see cref="ProceduralBodySettings.HugDistance"/>, <see cref="ProceduralBodySettings.PatDistance"/>), so the hips and
    /// both feet step in to them as the arms go out, sinking for someone seated, and back as the clip blends out. The root stays
    /// where it stands, and a walking body keeps to its walk. So it goes for what is held to someone at arm's length, a needle or
    /// food (<see cref="ProceduralCombatState.StepsIn"/>), but without sinking, and for someone on the floor it bends down to
    /// (<see cref="ProceduralCombatState.BendsTo"/>).
    /// </summary>
    internal sealed class TouchStep
    {
        /// <summary>The share of the way in that one foot takes to step: the other lifts just before the first is down.</summary>
        private const float FootShare = 0.6f;

        /// <summary>The furthest one stride takes a foot past the other, metres: a longer way in takes three steps, not two.</summary>
        private const float Stride = 0.6f;

        /// <summary>How high a foot lifts, metres.</summary>
        private const float FootLift = 0.06f;

        /// <summary>What stands between the two (a table) stops the step: looked for this high, for a body this wide, metres.</summary>
        private const float BlockHeight = 0.6f;
        private const float BlockRadius = 0.15f;

        /// <summary>From here a fist gets to someone's mouth or chest without straining, metres; what it holds comes on top.</summary>
        private const float ArmsLength = 0.52f;

        /// <summary>From here a body bent right over gets a hand to someone on the floor, metres.</summary>
        private const float BentLength = 0.45f;

        /// <summary>A step in with something held takes at least a second for this many metres: from far off it comes later than the arm.</summary>
        private const float HeldOutPace = 1.4f;

        /// <summary>How fast the step follows someone who moves, per second. Two who hug each other follow each other: slow enough to meet half way.</summary>
        private const float FollowRate = 12f;

        /// <summary>A standing body's chest and head bones over its feet, metres: someone lower is sunk to.</summary>
        private const float OwnChestHeight = 1.08f;
        private const float OwnHeadHeight = 1.3f;

        /// <summary>A touch cut off (a swing, a stagger) steps back over at least this long, seconds.</summary>
        private const float ShortestSeconds = 0.2f;

        // How far in, 0 to 1, and the whole way there, world space.
        private float _in;
        private Vector3 _way;
        // The least it takes to go all the way in, and back once the touch is over, seconds.
        private float _shortest = ShortestSeconds;

        /// <summary>
        /// How far in the body is <paramref name="time"/> into a touch that lands at <paramref name="contact"/> and which
        /// blends out from <paramref name="leaves"/> over <paramref name="leaveSeconds"/>, 0 to 1.
        /// </summary>
        public static float InAt(float time, float contact, float leaves, float leaveSeconds)
        {
            float closing = contact > 0f ? time / contact : 1f;
            float leaving = leaveSeconds > 0f ? (time - leaves) / leaveSeconds : time < leaves ? 0f : 1f;
            return Mathf.Clamp01(Mathf.Min(closing, 1f - leaving));
        }

        /// <summary>
        /// The way in from <paramref name="root"/> to someone whose chest or head is at <paramref name="target"/>: level, to
        /// <paramref name="distance"/> short of them and no further than <paramref name="mostStep"/>, and down by as much as that is
        /// under <paramref name="ownHeight"/>, the body's own, no more than <paramref name="mostSink"/>.
        /// </summary>
        public static Vector3 Way(Vector3 root, float ownHeight, Vector3 target, float distance, float mostStep, float mostSink)
        {
            Vector3 flat = Vector3.ProjectOnPlane(target - root, Vector3.up);
            float step = Mathf.Clamp(flat.magnitude - distance, 0f, mostStep);
            return (flat.normalized * step) + (Vector3.down * Mathf.Clamp(ownHeight - target.y, 0f, mostSink));
        }

        /// <summary>Follows the hug or pat that plays, or steps back from one that was cut off.</summary>
        public void Update(ProceduralFrame frame, ActionPlayer actions, float dt)
        {
            PreparedAction action = actions.Current;
            int touch = frame.Combat.ActionVariant;
            bool touches = action != null && actions.Kind == ProceduralAction.Interact && frame.Combat.HasActionTarget
                && (InteractionAnimation.TouchesSomeone(touch) || frame.Combat.StepsIn) && !frame.State.Seated && !frame.State.Floating;
            bool bends = !touches && frame.Combat.BendsTo && !frame.State.Seated && !frame.State.Floating;
            float target = touches
                ? InAt(actions.Clock, InteractionAnimation.ContactSeconds(touch), action.Source.BlendOutStart, action.Source.BlendOutSeconds)
                : bends ? 1f : 0f;
            if (touches || bends)
            {
                Vector3 way = touches ? WayTo(frame, touch)
                    : Way(frame.Root.position, 0f, frame.Combat.BendPoint, BentLength * frame.Rig.BodyScale, frame.Combat.BendRoom, 0f);
                // It follows them: they may walk, or step in to hug back.
                _way = _in > 0f ? Follow(_way, way, dt) : way;
                _shortest = frame.Combat.StepsIn || bends ? Mathf.Max(ShortestSeconds, _way.magnitude / HeldOutPace) : ShortestSeconds;
            }

            _in = float.IsNaN(actions.HeldTime) ? Mathf.MoveTowards(_in, target, dt / _shortest) : target;
        }

        /// <summary>The way in a moment on, following the one <paramref name="wanted"/> now.</summary>
        public static Vector3 Follow(Vector3 way, Vector3 wanted, float dt) => Vector3.Lerp(way, wanted, 1f - Mathf.Exp(-FollowRate * dt));

        /// <summary>The way in to whoever is touched, as far as nothing is between.</summary>
        private static Vector3 WayTo(ProceduralFrame frame, int touch)
        {
            ProceduralBodySettings body = frame.Body;
            ProceduralRig rig = frame.Rig;
            bool hugs = touch == InteractionAnimation.Hug;
            // The body's own height without the step's sink, which is on the hips already.
            float own = frame.Root.position.y + ((hugs ? OwnChestHeight : OwnHeadHeight) * rig.BodyScale);
            float distance = frame.Combat.StepsIn ? ArmsLength + frame.Combat.Standoff : hugs ? body.HugDistance : body.PatDistance;
            Vector3 way = Way(frame.Root.position, own, frame.Combat.ActionTarget, distance * rig.BodyScale,
                body.MaxHugStep, frame.Combat.StepsIn ? 0f : body.MaxHugSink);
            Vector3 level = Vector3.ProjectOnPlane(way, Vector3.up);
            Vector3 from = frame.Root.position + (Vector3.up * (BlockHeight * rig.BodyScale));
            if (Physics.SphereCast(from, BlockRadius, level, out RaycastHit hit, level.magnitude, frame.GroundMask, QueryTriggerInteraction.Ignore))
            {
                way += level.normalized * (hit.distance - level.magnitude);
            }

            return way;
        }

        /// <summary>After the hips and feet are placed, before the legs are solved: moves both by the step.</summary>
        public void Apply(ProceduralFrame frame, LegPoser legs)
        {
            float standing = 1f - frame.Blends.MoveBlend;
            if (_in <= 0f || standing <= 0f)
            {
                return;
            }

            Vector3 way = _way * standing;
            Vector3 level = Vector3.ProjectOnPlane(way, Vector3.up);
            Feet(_in, level.magnitude > Stride, out float left, out float right, out float leftLift, out float rightLift);
            float hips = ProceduralMath.SmoothStep(0f, 1f, _in);
            frame.Rig.Hips.position += (level * ((left + right) * 0.5f)) + (Vector3.up * (way.y * hips));
            float lift = FootLift * Mathf.Clamp01(level.magnitude * 5f);
            legs.Nudge(true, (level * left) + (Vector3.up * (lift * leftLift)));
            legs.Nudge(false, (level * right) + (Vector3.up * (lift * rightLift)));
        }

        /// <summary>
        /// How far along the way each foot is and how high it is lifted (0 to 1 each), <paramref name="amount"/> of the way in: the
        /// left foot, then the right; a <paramref name="far"/> one takes the left half way, the right past it, and the left beside it.
        /// </summary>
        public static void Feet(float amount, bool far, out float left, out float right, out float leftLift, out float rightLift)
        {
            if (!far)
            {
                left = ProceduralMath.SmoothStep(0f, FootShare, amount);
                right = ProceduralMath.SmoothStep(1f - FootShare, 1f, amount);
                leftLift = Mathf.Sin(left * Mathf.PI);
                rightLift = Mathf.Sin(right * Mathf.PI);
                return;
            }

            float out1 = ProceduralMath.SmoothStep(0f, 0.4f, amount);
            float out2 = ProceduralMath.SmoothStep(0.6f, 1f, amount);
            left = (out1 + out2) * 0.5f;
            right = ProceduralMath.SmoothStep(0.2f, 0.8f, amount);
            leftLift = Mathf.Sin(out1 * Mathf.PI) + Mathf.Sin(out2 * Mathf.PI);
            rightLift = Mathf.Sin(right * Mathf.PI);
        }
    }
}
