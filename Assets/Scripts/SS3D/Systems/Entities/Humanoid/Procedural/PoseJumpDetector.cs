#if UNITY_EDITOR
using System;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// Finds the frames where a body's pose jumps: a point of it that moves or turns much more than carrying on as it went the frame
    /// before. A point must jump both in the world and against the body, so a teleport, a snapped turn and a walk are none.
    /// </summary>
    internal sealed class PoseJumpDetector
    {
        /// <summary>Longer than this between two poses says nothing about the motion between them, seconds.</summary>
        public const float LongestFrame = 0.1f;

        /// <summary>The frame time the limits are for, seconds.</summary>
        private const float LimitFrame = 1f / 60f;

        /// <summary>The least share of a limit a shorter frame gets: a pop is as large at any frame rate.</summary>
        private const float LeastLimitShare = 0.6f;

        /// <summary>A strike or a throw may move an arm this many times as far: a fist stops dead on its target.</summary>
        private const float ArmStrikes = 6f;

        /// <summary>
        /// What is watched, how far it may jump in a frame (centimetres, or degrees for a turn), and how many times as far in a strike.
        /// Set over what walks, turns, reaches and punches do in <c>PoseJumpScenarioTests</c>: a hurried step's foot sets off at 20 cm.
        /// </summary>
        public static readonly Point[] Points =
        {
            new("hips", false, 4f, 1.5f, rig => rig.Hips),
            new("chest turn", true, 12f, 2f, rig => rig.Chest),
            new("head turn", true, 14f, 1.5f, rig => rig.Head),
            new("left hand", false, 12f, ArmStrikes, rig => rig.ArmLeft.End),
            new("right hand", false, 12f, ArmStrikes, rig => rig.ArmRight.End),
            new("left elbow", false, 9f, ArmStrikes, rig => rig.ArmLeft.Lower),
            new("right elbow", false, 9f, ArmStrikes, rig => rig.ArmRight.Lower),
            new("left foot", false, 26f, 1f, rig => rig.LegLeft.End),
            new("right foot", false, 26f, 1f, rig => rig.LegRight.End),
        };

        private readonly Sample[] _last = new Sample[Points.Length];
        private readonly float[] _jumps = new float[Points.Length];
        private readonly float[] _shares = new float[Points.Length];
        private float _lastSeconds;
        private int _seen;

        /// <summary>How far each point jumped in the last frame, in its own unit (<see cref="Points"/>).</summary>
        public float[] Jumps => _jumps;

        /// <summary>The same as a share of how far each may: over 1 is a jump.</summary>
        public float[] Shares => _shares;

        /// <summary>The point furthest past its limit in the last frame.</summary>
        public int Worst
        {
            get
            {
                int worst = 0;
                for (int i = 1; i < _shares.Length; i++)
                {
                    worst = _shares[i] > _shares[worst] ? i : worst;
                }

                return worst;
            }
        }

        /// <summary>An arm of <paramref name="body"/> strikes, shoves or throws.</summary>
        public static bool Strikes(ProceduralHumanoidAnimator body) =>
            body.ActionWeight > 0f && (body.ActionKind is ProceduralAction.Swing or ProceduralAction.Throw || Shoves(body.ActionKind, body.Combat));

        /// <summary>A shove plays the reach's take: only the state asking for it tells them apart.</summary>
        public static bool Shoves(ProceduralAction playing, in ProceduralCombatState combat) =>
            playing == ProceduralAction.Interact && combat.ActionVariant == InteractionAnimation.Shove;

        /// <summary>The next pose follows none: the body was not shown, or something else held its bones.</summary>
        public void Forget() => _seen = 0;

        /// <summary>
        /// Reads the pose <paramref name="rig"/> shows, <paramref name="seconds"/> after the last one; true when a point jumped further
        /// than it may. <paramref name="strikes"/>: an arm strikes or throws (<see cref="Strikes"/>).
        /// </summary>
        public bool Step(ProceduralRig rig, float seconds, bool strikes)
        {
            if (seconds <= 0f || seconds > LongestFrame)
            {
                Forget();
            }

            bool jumped = false;
            // Smooth motion strays from a straight line with the square of the frame's time.
            float share = Mathf.Max(LeastLimitShare, seconds * seconds / (LimitFrame * LimitFrame));
            float carry = _lastSeconds > 0f ? seconds / _lastSeconds : 0f;
            Quaternion toRoot = Quaternion.Inverse(rig.Root.rotation);
            for (int i = 0; i < Points.Length; i++)
            {
                Point point = Points[i];
                Sample now = Sample.Of(point.Bone(rig), rig.Root.position, toRoot);
                _jumps[i] = _shares[i] = 0f;
                if (_seen > 0)
                {
                    now.Measure(_last[i], point.Turns);
                }

                if (_seen > 1)
                {
                    float world = (now.WorldMove - (_last[i].WorldMove * carry)).magnitude;
                    float body = (now.BodyMove - (_last[i].BodyMove * carry)).magnitude;
                    _jumps[i] = Mathf.Min(world, body);
                    _shares[i] = _jumps[i] / (point.Limit * share * (strikes ? point.StrikeAllowance : 1f));
                    jumped |= _shares[i] > 1f;
                }

                _last[i] = now;
            }

            _lastSeconds = seconds;
            _seen++;
            return jumped;
        }

        /// <summary>One watched bone.</summary>
        public readonly struct Point
        {
            public readonly string Name;
            public readonly bool Turns;
            public readonly float Limit;
            public readonly float StrikeAllowance;
            public readonly Func<ProceduralRig, Transform> Bone;

            public Point(string name, bool turns, float limit, float strikeAllowance, Func<ProceduralRig, Transform> bone)
            {
                Name = name;
                Turns = turns;
                Limit = limit;
                StrikeAllowance = strikeAllowance;
                Bone = bone;
            }
        }

        private struct Sample
        {
            public Vector3 WorldMove;
            public Vector3 BodyMove;
            private Vector3 _position;
            private Vector3 _bodyPosition;
            private Quaternion _rotation;
            private Quaternion _bodyRotation;

            public static Sample Of(Transform bone, Vector3 root, Quaternion toRoot) => new()
            {
                _position = bone.position,
                _bodyPosition = toRoot * (bone.position - root),
                _rotation = bone.rotation,
                _bodyRotation = toRoot * bone.rotation,
            };

            /// <summary>How far it moved since <paramref name="last"/>, centimetres, or turned, degrees about each axis.</summary>
            public void Measure(in Sample last, bool turns)
            {
                WorldMove = turns ? Turn(last._rotation, _rotation) : (_position - last._position) * 100f;
                BodyMove = turns ? Turn(last._bodyRotation, _bodyRotation) : (_bodyPosition - last._bodyPosition) * 100f;
            }

            private static Vector3 Turn(Quaternion from, Quaternion to)
            {
                (to * Quaternion.Inverse(from)).ToAngleAxis(out float angle, out Vector3 axis);
                if (angle > 180f)
                {
                    angle -= 360f;
                }

                return Mathf.Abs(angle) < 0.001f ? Vector3.zero : axis * angle;
            }
        }
    }
}
#endif
