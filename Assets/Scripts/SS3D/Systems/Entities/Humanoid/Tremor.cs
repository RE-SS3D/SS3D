using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The tremble of a body going without a drug it needs (chemistry.md §8c), laid over its pose for one frame at a time: small
    /// quick swings that run down each arm to the hand and swell and ebb, and now and then a shiver through the shoulders and head.
    /// Hips and legs are left alone, so it stands still on its feet. EditMode tests: <c>TremorTests</c>.
    /// </summary>
    internal sealed class Tremor
    {
        // Degrees each part swings either way, at full strength.
        private const float ChestSwing = 0.7f;
        private const float HeadSwing = 1.8f;
        private const float UpperArmSwing = 3f;
        private const float ForearmSwing = 5f;
        private const float HandSwing = 7f;

        /// <summary>How far each part of an arm is behind the one above it, in radians: the swing runs down to the hand.</summary>
        private const float Lag = 0.7f;

        /// <summary>Swings a second, the two arms a little apart so that they never keep time.</summary>
        private const float LeftArmRate = 5.6f;
        private const float RightArmRate = 6.3f;
        private const float HeadRate = 4.7f;
        private const float ShiverRate = 7.5f;

        /// <summary>The share by which a rate drifts up and down.</summary>
        private const float RateDrift = 0.25f;

        // What a shiver adds at full strength, in degrees.
        private const float ShiverShrug = 7f;
        private const float ShiverHunch = 5f;
        private const float ShiverTwist = 2f;
        private const float ShiverHead = 4f;

        private const float ShiverSeconds = 0.9f;

        /// <summary>Seconds between shivers, just shaking and at full strength.</summary>
        private static readonly Vector2 ShiverEvery = new(10f, 4f);

        /// <summary>What an arm in the middle of an action keeps of its tremble, and both arms holding one thing.</summary>
        private const float BusyArm = 0.45f;

        // How fast it comes on and lets go, in strength a second.
        private const float Rise = 0.4f;
        private const float Fall = 1.2f;

        /// <summary>How the swings grow with the strength: under 1 a slight tremble is still seen from above.</summary>
        private const float Growth = 0.75f;

        private const int BoneCount = 10;

        private readonly System.Random _random;
        private readonly Transform[] _bones = new Transform[BoneCount];
        private readonly Quaternion[] _rests = new Quaternion[BoneCount];
        private readonly float _seed;
        private int _posed;
        private float _time;
        private float _leftArm;
        private float _rightArm;
        private float _head;
        private float _shiver;
        private float _untilShiver;

        public Tremor(int seed)
        {
            _random = new System.Random(seed);
            _seed = (float)_random.NextDouble() * 100f;
            _untilShiver = ShiverEvery.y * (float)_random.NextDouble();
        }

        /// <summary>How hard it shakes now, 0 to 1: it follows what it is given, a little behind.</summary>
        public float Strength { get; private set; }

        /// <summary>Runs it on by <paramref name="seconds"/> toward <paramref name="strength"/>, 0 to 1.</summary>
        public void Step(float strength, float seconds)
        {
            Strength = Mathf.MoveTowards(Strength, strength, (strength > Strength ? Rise : Fall) * seconds);
            _time += seconds;
            _leftArm = Swung(_leftArm, LeftArmRate, 1f, seconds);
            _rightArm = Swung(_rightArm, RightArmRate, 2f, seconds);
            _head = Swung(_head, HeadRate, 3f, seconds);
            _untilShiver -= seconds;
            if (_untilShiver <= -ShiverSeconds)
            {
                _untilShiver = Mathf.Lerp(ShiverEvery.x, ShiverEvery.y, Strength) * Mathf.Lerp(0.6f, 1.4f, (float)_random.NextDouble());
            }

            float into = Mathf.Clamp01(-_untilShiver / ShiverSeconds);
            _shiver = Mathf.Pow(Mathf.Sin(into * Mathf.PI), 2f);
        }

        /// <summary>Lays it over the pose <paramref name="body"/> has now, until <see cref="Restore"/>.</summary>
        public void Pose(ProceduralHumanoidAnimator body)
        {
            Restore();
            ProceduralRig rig = body.Rig;
            Transform root = body.transform;
            bool holdsWithBoth = body.TryHoldWithBoth(out SupportGrip grip);
            float strength = Mathf.Pow(Strength, Growth);
            float shiver = _shiver * strength;
            float quick = _time * ShiverRate * 2f * Mathf.PI;

            float chest = strength * Swell(4f) * ChestSwing;
            Turn(rig.Chest, root,
                (chest * Mathf.Sin(_head * 0.8f)) + (shiver * ShiverHunch),
                shiver * ShiverTwist * Mathf.Sin(quick),
                chest * Mathf.Sin(_leftArm * 0.7f));
            Turn(rig.ShoulderLeft, root, 0f, 0f, -shiver * ShiverShrug);
            Turn(rig.ShoulderRight, root, 0f, 0f, shiver * ShiverShrug);
            PoseArm(rig.ArmLeft, root, _leftArm, strength * Swell(5f) * Mathf.Lerp(1f, BusyArm, holdsWithBoth ? 1f : body.ArmTaken(left: true)));
            PoseArm(rig.ArmRight, root, _rightArm, strength * Swell(6f) * Mathf.Lerp(1f, BusyArm, holdsWithBoth ? 1f : body.ArmTaken(left: false)));
            Turn(rig.Head, root,
                strength * Swell(7f) * HeadSwing * Mathf.Sin(_head),
                shiver * ShiverHead * Mathf.Sin(quick + 0.9f),
                0f);

            if (holdsWithBoth)
            {
                grip.Restore();
            }
        }

        /// <summary>Puts the bones back as they were posed, so that it never builds up on a body that skips a frame.</summary>
        public void Restore()
        {
            // The last first: a hand's own turn, then the arm it hangs from.
            for (int i = _posed - 1; i >= 0; i--)
            {
                if (_bones[i] != null)
                {
                    _bones[i].localRotation = _rests[i];
                }
            }

            _posed = 0;
        }

        // Fore and aft with some of it sideways and a beat behind, so that the hand draws a small loop, not a line.
        private void PoseArm(TwoBoneChain arm, Transform root, float swing, float strength)
        {
            strength *= 1f + (0.5f * _shiver);
            Turn(arm.Upper, root, strength * UpperArmSwing * Mathf.Sin(swing), 0f, strength * UpperArmSwing * 0.5f * Mathf.Cos(swing));
            Turn(arm.Lower, root, strength * ForearmSwing * Mathf.Sin(swing - Lag), 0f, strength * ForearmSwing * 0.5f * Mathf.Cos(swing - Lag));
            Turn(arm.End, root, strength * HandSwing * Mathf.Sin(swing - (2f * Lag)), 0f, strength * HandSwing * 0.5f * Mathf.Cos(swing - (2f * Lag)));
        }

        // By the body's own axes: a nod, a turn and a tilt, in degrees.
        private void Turn(Transform bone, Transform root, float nod, float turn, float tilt)
        {
            if (bone == null)
            {
                return;
            }

            _bones[_posed] = bone;
            _rests[_posed++] = bone.localRotation;
            bone.rotation = Quaternion.AngleAxis(nod, root.right) * Quaternion.AngleAxis(turn, root.up) * Quaternion.AngleAxis(tilt, root.forward)
                * bone.rotation;
        }

        private float Swung(float swing, float rate, float row, float seconds) =>
            swing + (seconds * 2f * Mathf.PI * rate * (1f + (RateDrift * ((2f * Mathf.PerlinNoise(_time * 0.8f, _seed + row)) - 1f))));

        // It comes and goes over a second or two, and no two swings are as wide: one that keeps its size looks like a machine.
        private float Swell(float row)
        {
            float comes = Mathf.InverseLerp(0.25f, 0.7f, Mathf.PerlinNoise(_time * 0.8f, _seed + row));
            float uneven = Mathf.InverseLerp(0.2f, 0.8f, Mathf.PerlinNoise(_time * 3.7f, _seed + row + 20f));
            return Mathf.Lerp(0.25f, 1f, comes) * Mathf.Lerp(0.55f, 1.15f, uneven);
        }
    }
}
