using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Injured movement (Phase 4, decisions 26, 27, 34–36). While the body limps (<see cref="ProceduralBodyState.LimpSide"/>)
    /// the Injured stance captured from the twin replaces the base stance (<see cref="StanceMixer"/>): its idle by severity
    /// (the stumble idle as <see cref="ProceduralBodyState.InjuredLeg"/> passes 0.55–0.7) and its walking and running poses.
    /// In a combat stance the combat stance keeps the spine, chest, shoulders and arms, as the game's Upper Body layer does
    /// over its Injured Locomotion. The twin's injured clips limp on the right leg; a left limp takes them mirrored. On top,
    /// the gait limps on the hurt leg, by the twin's measured limp at a full one: the bad foot drags low and lands short, it
    /// bears weight on its toes, the hips see-saw up over it and down over the good leg, and the chest leans over it. An
    /// injured wave plays as a whole-body one-shot. The hurting overlay is <see cref="HurtingOverlay"/>'s.
    /// </summary>
    public sealed class LimpModel
    {
        /// <summary>The injured wave's Animator state: the action captured from it.</summary>
        public const string WaveActionName = "Injured Wave";

        // The game's injured idle 1D tree: the injured idle up to 0.55 of InjuredLeg, the stumble idle from 0.7.
        private const float StumbleFrom = 0.55f;
        private const float StumbleFull = 0.7f;

        private float _injuredBlend;
        private float _limp;
        private int _waveSequence;
        private bool _waveSequenceSeen;

        /// <summary>How much the body limps now, 0 to 1 (eased toward <see cref="LimpAmount"/>).</summary>
        internal float Amount => _limp;

        /// <summary>How far the Injured stance holds the base now, 0 to 1.</summary>
        internal float InjuredBlend => _injuredBlend;

        /// <summary>How much a body limps, 0 to 1: none at the game's limp line, a full limp at a disabled leg (decision 35).</summary>
        public static float LimpAmount(LimpSide side, float injuredLeg, ProceduralBodySettings body)
        {
            return side == LimpSide.None ? 0f : Mathf.InverseLerp(body.LimpFrom, body.LimpFull, injuredLeg);
        }

        /// <summary>The stumble idle's share of the injured idle at this much of a leg injury.</summary>
        internal static float StumbleShare(float injuredLeg) => Mathf.InverseLerp(StumbleFrom, StumbleFull, injuredLeg);

        /// <summary>After the stance: eases the Injured stance and the limp in or out, and moves the stance's measure toward the Injured stance's.</summary>
        internal void Update(ProceduralFrame frame, StanceMixer stances, float dt)
        {
            ProceduralBodyState state = frame.State;
            ProceduralBodySettings body = frame.Body;
            bool limping = state.LimpSide != LimpSide.None && frame.Standing;
            HumanoidKeyPose injured = limping ? stances.InjuredPose(frame, body.InjuredPose) : null;
            _injuredBlend = Mathf.MoveTowards(_injuredBlend, injured != null ? 1f : 0f, dt / Mathf.Max(0.01f, body.InjuredBlendSeconds));
            _limp = Mathf.MoveTowards(_limp, limping ? LimpAmount(state.LimpSide, state.InjuredLeg, body) : 0f, dt * body.LimpBlendRate);
            if (_injuredBlend <= 0.001f || injured == null)
            {
                return;
            }

            StanceMeasure injuredMeasure = stances.Measure(frame, injured);
            HumanoidKeyPose stumble = stances.InjuredPose(frame, body.InjuredStumblePose);
            float stumbleShare = StumbleShare(state.InjuredLeg);
            if (stumble != null && stumbleShare > 0f)
            {
                injuredMeasure = StanceMeasure.Lerp(injuredMeasure, stances.Measure(frame, stumble), stumbleShare);
            }

            // In a combat stance the arms and shoulders stay the combat stance's; the legs, hips and head go injured. The feet
            // stand where the Injured stance puts them, but keep the base stance's shape: the averaged injured idles hold the
            // feet off the floor at times (on the toes), which would hold every planted ankle up.
            StanceMeasure measure = frame.Measure;
            StanceMeasure blended = StanceMeasure.Lerp(measure, injuredMeasure, _injuredBlend);
            blended.Left = PlacedLike(measure.Left, blended.Left);
            blended.Right = PlacedLike(measure.Right, blended.Right);
            float keepUpper = stances.CombatBlend;
            blended.ShoulderYaw = Mathf.LerpAngle(blended.ShoulderYaw, measure.ShoulderYaw, keepUpper);
            blended.ArmHangLeft = Mathf.LerpAngle(blended.ArmHangLeft, measure.ArmHangLeft, keepUpper);
            blended.ArmHangRight = Mathf.LerpAngle(blended.ArmHangRight, measure.ArmHangRight, keepUpper);
            frame.Measure = blended;
            frame.Gait.SetIdleStance(blended.Left.AnkleRoot, blended.Right.AnkleRoot);
        }

        /// <summary>
        /// Starts the injured wave when the state asks for it (a new sequence) and the body limps on its feet; a body
        /// <paramref name="onFloor"/> starts nothing.
        /// </summary>
        internal void UpdateWave(ProceduralFrame frame, ActionPlayer actions, bool onFloor)
        {
            if (!_waveSequenceSeen)
            {
                _waveSequence = frame.State.WaveSequence;
                _waveSequenceSeen = true;
                return;
            }

            if (frame.State.WaveSequence == _waveSequence)
            {
                return;
            }

            _waveSequence = frame.State.WaveSequence;
            // The controller's wave needs a limp; a staggered or downed body does not wave.
            if (frame.State.LimpSide == LimpSide.None || !frame.Standing || frame.Combat.Staggered || frame.ActionLibrary == null
                || !frame.ActionLibrary.TryGet(WaveActionName, out HumanoidAction wave))
            {
                return;
            }

            actions.Begin(frame, wave, frame.State.LimpSide == LimpSide.Left, ProceduralAction.Wave, onFloor);
        }

        /// <summary>The bad foot tips onto its toes while the body walks: its planted pitch, degrees (negative lifts the heel).</summary>
        internal float FootPitch(ProceduralFrame frame, FootState foot)
        {
            return IsLimpingFoot(frame, foot) && !foot.IsSwinging ? -_limp * frame.Blends.MoveBlend * frame.Body.LimpHeelLift : 0f;
        }

        /// <summary>
        /// The bad leg bears no weight while the body passes over it, as the twin's injured walk holds it: the planted foot stays
        /// where it is but rises off the floor on a smooth bump over its stance (the good leg carries the body; the bad one is
        /// then dragged forward low). Metres.
        /// </summary>
        internal float Hover(ProceduralFrame frame, FootState foot)
        {
            if (!IsLimpingFoot(frame, foot) || foot.IsSwinging)
            {
                return 0f;
            }

            float stance = frame.Gait.DutyFactor / Mathf.Max(0.05f, frame.Gait.StrideFrequency);
            float t = Mathf.Clamp01(foot.PlantedTime / Mathf.Max(0.05f, stance));
            return _limp * frame.Blends.MoveBlend * frame.Body.LimpHover * Mathf.Sin(t * Mathf.PI);
        }

        /// <summary>The hips' see-saw: up while the good foot swings (the body on its bad leg's toes), down while the bad one does.</summary>
        internal float HipsLift(ProceduralFrame frame)
        {
            if (_limp <= 0f)
            {
                return 0f;
            }

            FootState bad = frame.LimpSign < 0f ? frame.Gait.Left : frame.Gait.Right;
            FootState good = frame.LimpSign < 0f ? frame.Gait.Right : frame.Gait.Left;
            return _limp * frame.Blends.MoveBlend * frame.Body.LimpHipsSeeSaw * (ProceduralMath.SwingArc(good) - ProceduralMath.SwingArc(bad));
        }

        /// <summary>
        /// The chest rocks over whichever leg bears the body, as the twin's does (about 1 cm each way about its lean over the bad
        /// side, which the captured stance holds): degrees about the body's forward, positive toward the bad leg.
        /// </summary>
        internal float Lean(ProceduralFrame frame)
        {
            if (_limp <= 0f)
            {
                return 0f;
            }

            FootState bad = frame.LimpSign < 0f ? frame.Gait.Left : frame.Gait.Right;
            FootState good = frame.LimpSign < 0f ? frame.Gait.Right : frame.Gait.Left;
            return -frame.LimpSign * _limp * frame.Blends.MoveBlend * frame.Body.LimpLean
                * (ProceduralMath.SwingArc(good) - ProceduralMath.SwingArc(bad));
        }

        /// <summary>A foot of <paramref name="shape"/>'s shape standing where <paramref name="placed"/> stands.</summary>
        private static FootGeometry PlacedLike(FootGeometry shape, FootGeometry placed)
        {
            shape.AnkleRoot = new Vector3(placed.AnkleRoot.x, shape.AnkleRoot.y, placed.AnkleRoot.z);
            return shape;
        }

        private bool IsLimpingFoot(ProceduralFrame frame, FootState foot)
        {
            return _limp > 0f && frame.LimpSign != 0f && Mathf.Sign(frame.LimpSign) == foot.Side;
        }
    }
}
