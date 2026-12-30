using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The body's weight behind a swing: the striking shoulder draws back a little over the windup and comes through with the
    /// blow, the torso leaning and the hips moving in with it. A blow that lands stops there (<see cref="StrikeKickback"/> throws
    /// it back); one that meets nothing carries the body on past, and it takes a moment to come back. The swing's arm still plays
    /// alone (<see cref="ActionPlayer.ArmOnly"/>): the other one only rides on the shoulders. Goes on before the head is levelled, so
    /// the eyes stay on the target, and before <see cref="StrikePull"/>, which still puts the fist where it was aimed.
    /// </summary>
    internal sealed class SwingWeight
    {
        /// <summary>How much of the windup draws back; the rest drives in.</summary>
        private const float CoilShare = 0.4f;

        /// <summary>Seconds the weight takes to come off a blow that landed.</summary>
        private const float LandedSeconds = 0.25f;

        /// <summary>The most a heavy weapon adds: past it the feet would have to step.</summary>
        private const float MaxHeft = 1.5f;

        // Where the weight is: along the blow in root space, and round toward it (positive turns the right shoulder back).
        private SecondOrderVector _lean;
        private SecondOrderFloat _spin;
        private Vector3 _leaning;
        private float _spinning;
        private Vector3 _toward = Vector3.forward;
        private float _side = 1f;
        private float _strength;
        private bool _driving;
        private bool _struck;
        private bool _missed;
        private float _since;

        /// <summary>How far the weight moved the hips this frame, world; the camera does not follow it.</summary>
        public Vector3 HipShift { get; private set; }

        /// <summary>How far the body is into its swing: 1 is a plain blow's reach, more is carried past, below 0 drawn back.</summary>
        internal float Value => -_spinning * _side;

        /// <summary>After the actions: where the playing swing has the body's weight. Held still for the viewer's clip editing (<paramref name="pullOff"/>).</summary>
        public void Update(ProceduralFrame frame, ActionPlayer actions, bool pullOff, float dt)
        {
            ProceduralBodySettings body = frame.Body;
            float drive = pullOff ? 0f : Drive(frame, actions, dt) * _strength;
            // A punch draws its shoulder back harder than its hips and lean: thrown back and in within 0.1 s, those jerk.
            float turn = drive < 0f && actions.IsPunch ? drive * body.PunchCoil / Mathf.Max(0.01f, body.SwingCoil) : drive;
            SpringShape spring = _driving && !_struck && actions.IsPunch ? body.PunchWindupSpring : body.SwingWeightSpring;
            _leaning = _lean.Update(_toward * drive, dt, body.SwingWeightSpring);
            _spinning = _spin.Update(-_side * turn, dt, spring);
        }

        /// <summary>Before the legs, which then bend to the feet: the hips go with the blow.</summary>
        public void ShiftPelvis(ProceduralFrame frame)
        {
            HipShift = Vector3.zero;
            // Seated, the hips are the seat's; floating, there is nothing to push off.
            if (frame.State.Seated || frame.State.Floating || _leaning.sqrMagnitude < 1e-8f)
            {
                return;
            }

            HipShift = frame.Root.rotation * (_leaning * (frame.Body.SwingHipShift * frame.Rig.BodyScale));
            frame.Rig.Hips.position += HipShift;
        }

        /// <summary>The torso leans in and turns, over the aim.</summary>
        public void Apply(ProceduralFrame frame)
        {
            if (_leaning.sqrMagnitude < 1e-8f && Mathf.Abs(_spinning) < 0.0001f)
            {
                return;
            }

            ProceduralBodySettings body = frame.Body;
            ProceduralRig rig = frame.Rig;
            Vector3 tip = _leaning * body.SwingLeanDegrees;
            float spin = _spinning * body.SwingSpinDegrees;
            HitReactions.TipBone(frame.Root, rig.Spine, tip * body.FlinchSpineShare);
            HitReactions.TipBone(frame.Root, rig.Chest, tip * (1f - body.FlinchSpineShare));
            HitReactions.Spin(rig.Spine, spin * body.FlinchSpineShare);
            HitReactions.Spin(rig.Chest, spin * (1f - body.FlinchSpineShare));
        }

        /// <summary>Back over the feet at once, the swing let go.</summary>
        public void Forget()
        {
            _lean = default;
            _spin = default;
            _leaning = Vector3.zero;
            _spinning = 0f;
            _driving = false;
            _struck = false;
            HipShift = Vector3.zero;
        }

        /// <summary>Where the weight goes over a windup, <paramref name="share"/> of it gone: back by <paramref name="coil"/>, then all the way in.</summary>
        internal static float Windup(float share, float coil) => share < CoilShare
            ? -coil * ProceduralMath.SmoothStep(0f, CoilShare, share)
            : Mathf.Lerp(-coil, 1f, ProceduralMath.SmoothStep(CoilShare, 1f, share));

        private float Drive(ProceduralFrame frame, ActionPlayer actions, float dt)
        {
            ProceduralBodySettings body = frame.Body;
            PreparedAction action = actions.Current;
            // A held frame is being edited (the viewer).
            bool swinging = action != null && actions.Kind == ProceduralAction.Swing && action.HasMark && float.IsNaN(actions.HeldTime);
            if (swinging && actions.Clock < action.Mark)
            {
                Aim(frame, actions);
                _driving = true;
                _struck = false;
                _since = 0f;
                return Windup(actions.Clock / action.Mark, body.SwingCoil);
            }

            if (!_driving || (!swinging && !_struck))
            {
                // Cut off before it struck (a stagger): there is nothing to follow through.
                _driving = false;
                return 0f;
            }

            if (!_struck)
            {
                // Only the contact tells: whoever was in reach at the click may have left it.
                _struck = true;
                _missed = !actions.Contact.Meets;
            }

            // At its contact the blow leans on what it struck.
            _since += swinging && actions.Clock <= action.Mark ? 0f : dt;
            float seconds = _missed ? body.SwingMissSeconds : LandedSeconds;
            _driving = _since < seconds;
            return (_missed ? 1f + body.SwingMissCarry : 1f) * (1f - ProceduralMath.SmoothStep(0f, seconds, _since));
        }

        /// <summary>Which way the blow goes, over the floor, and how hard.</summary>
        private void Aim(ProceduralFrame frame, ActionPlayer actions)
        {
            ProceduralCombatState combat = frame.Combat;
            _side = actions.Current.Mirrored ? -1f : 1f;
            _strength = frame.Body.SwingWeight * Mathf.Min(MaxHeft, Recoil.KickScale(combat.StrikeHeft)) * actions.Amplitude;
            Vector3 toward = combat.HasActionTarget ? combat.ActionTarget - frame.Root.position
                : combat.HasAimPoint ? combat.AimPoint - frame.Root.position
                : frame.Root.forward;
            toward = Quaternion.Inverse(frame.Root.rotation) * toward;
            toward.y = 0f;
            _toward = toward.sqrMagnitude > 1e-4f ? toward.normalized : Vector3.forward;
        }
    }
}
