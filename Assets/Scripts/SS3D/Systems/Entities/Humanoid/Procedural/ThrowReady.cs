using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// A throw readied (throw mode; the owner, 2026-11-30: no aim assist UI, the character turns naturally to the throw's
    /// direction, juicy): the arm cocked for the throw, further back the further the target, from below up close and from
    /// above far off, the torso and head turning ahead of the feet toward the aim and the free hand pointing at it, with a
    /// little living sway. <see cref="ThrowMotion"/> poses it and throws out of it.
    /// </summary>
    internal sealed class ThrowReady
    {
        /// <summary>The free hand and the torso follow the aim's height this far, degrees.</summary>
        private const float MaxPointUp = 40f;
        private const float MaxPointDown = 25f;

        private const float SwayHertz = 0.8f;
        private const float SwayHand = 0.035f;
        private const float SwayTwist = 2.5f;
        private const float SwayHips = 0.006f;

        /// <summary>
        /// Into the ready quickly with a little give, out of it without. The head finds the aim first and the torso just
        /// behind it, both ahead of the feet (<c>HumanoidController.FaceThrow</c>).
        /// </summary>
        private static readonly SpringShape Raise = new(2.4f, 0.8f, 0.5f);
        private static readonly SpringShape Lower = new(2.4f, 1f, 0.5f);
        private static readonly SpringShape Look = new(5.5f, 0.9f, 0.8f);
        private static readonly SpringShape Follow = new(4f, 0.75f, 0.8f);
        private static readonly SpringShape Change = new(2.2f, 0.9f, 0f);

        private SecondOrderFloat _weight;
        /// <summary>0 readied from below, 1 from above.</summary>
        private SecondOrderFloat _above;
        private SecondOrderFloat _reach;
        /// <summary>World yaw, unwrapped so the spring never goes the long way round.</summary>
        private SecondOrderFloat _yaw;
        private SecondOrderFloat _look;
        private SecondOrderFloat _pitch;
        private float _yawTarget;
        private float _pitchTarget;
        private float _aboveTarget;
        private float _reachTarget;
        private float _seconds;
        private bool _active;

        /// <summary>How much of the body the ready holds now, 0 to 1.</summary>
        public float Weight { get; private set; }

        /// <summary>The way and the height it points, as smoothed, degrees.</summary>
        public float Yaw => _yaw.Value;

        public float Pitch => _pitch.Value;

        /// <summary>The way the head looks, ahead of the torso, degrees.</summary>
        public float LookYaw => _look.Value;

        /// <summary>Readied from above (a far target) rather than from below.</summary>
        public bool Above => _above.Value > 0.5f;

        /// <summary>How far the ready is from above the head rather than from below the waist, 0 (below) to 1 (above), as it blends between them.</summary>
        public float AboveFraction => Mathf.Clamp01(_above.Value);

        public void Reset()
        {
            _active = false;
            Weight = 0f;
        }

        /// <summary>Follows the state's ready and aim; <paramref name="blocked"/> lets it go (a throw, a stagger, the floor).</summary>
        public void Update(ProceduralFrame frame, bool blocked, float dt)
        {
            ProceduralCombatState combat = frame.Combat;
            bool on = combat.ThrowReady && !blocked;
            if (!on && !_active)
            {
                return;
            }

            if (on)
            {
                _aboveTarget = combat.ThrowReadyVariant == ThrowAnimation.Underhand ? 0f : 1f;
                _reachTarget = combat.ThrowReach;
                _pitchTarget = Mathf.Clamp(combat.ThrowAimPitch, -MaxPointDown, MaxPointUp);
            }

            if (!_active)
            {
                // The torso swings round from where the body faces.
                _active = true;
                _seconds = 0f;
                _yawTarget = frame.Root.eulerAngles.y;
                _yaw.Reset(_yawTarget);
                _look.Reset(_yawTarget);
                _pitch.Reset(0f);
                _weight.Reset(0f);
                _above.Reset(_aboveTarget);
                _reach.Reset(_reachTarget);
            }

            if (on)
            {
                _yawTarget += Mathf.DeltaAngle(_yawTarget, combat.ThrowAimYaw);
            }

            _seconds += dt;
            _yaw.Update(_yawTarget, dt, Follow);
            _look.Update(_yawTarget, dt, Look);
            _pitch.Update(_pitchTarget, dt, Follow);
            _above.Update(_aboveTarget, dt, Change);
            _reach.Update(_reachTarget, dt, Change);
            Weight = Mathf.Clamp01(_weight.Update(on ? 1f : 0f, dt, on ? Raise : Lower));
            if (!on && Weight <= 0.002f)
            {
                Reset();
            }
        }

        /// <summary>The held pose now.</summary>
        public ThrowMotion.Key Pose()
        {
            float reach = Mathf.Clamp01(_reach.Value);
            ThrowMotion.Key key = ThrowMotion.Key.Lerp(ThrowMotion.Ready(true, reach), ThrowMotion.Ready(false, reach),
                Mathf.Clamp01(_above.Value));
            float beat = _seconds * SwayHertz * 2f * Mathf.PI;
            return key.Nudged(new Vector3(0f, Mathf.Sin(beat) * SwayHand, Mathf.Sin(beat + 1.3f) * SwayHand * 0.7f),
                    Mathf.Sin(beat * 0.5f) * SwayTwist, new Vector3(0f, Mathf.Sin(beat) * SwayHips, 0f))
                .Tilted(Pitch)
                .Stepped(1f);
        }
    }
}
