using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests
{
    /// <summary>
    /// A procedural Human on a flat floor, driven by the viewer's movement driver at a fixed frame rate, with the final
    /// bones read back every frame. The look rules of the procedural body (feet down, knees, turns, leg clearance) are
    /// measured on what is drawn, which the gait's own tests cannot see.
    /// </summary>
    public sealed class ProceduralBodyProbe : IDisposable
    {
        private const string HumanPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";
        private const string SettingsPath = "Assets/Settings/ProceduralAnimationSettings.asset";
        private const int FloorLayer = 31;
        private const float ShinClearance = 0.11f;
        /// <summary>An ankle within this of the floor counts as on it, as in ProceduralBodyScenarios.</summary>
        private const float AnkleOnFloor = 0.11f;

        private readonly ProceduralAnimationSettings _settings;
        private readonly GameObject _floor;
        private GameObject _human;

        public ProceduralBodyProbe()
        {
            _settings = AssetDatabase.LoadAssetAtPath<ProceduralAnimationSettings>(SettingsPath);
            _floor = new GameObject("ProbeFloor") { layer = FloorLayer, hideFlags = HideFlags.DontSave };
            BoxCollider box = _floor.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, -0.5f, 0f);
            box.size = new Vector3(200f, 1f, 200f);
            Physics.SyncTransforms();
        }

        public void Dispose()
        {
            DestroyBody();
            Object.DestroyImmediate(_floor);
        }

        /// <summary>One scripted run: the driver's program (or the input over time), measured after the warm-up.</summary>
        public sealed class Script
        {
            public string Name;
            public ViewerProgram Program = ViewerProgram.Manual;
            public float Seconds;
            public float Warmup = 0.5f;
            public Func<float, Vector2> Input = _ => Vector2.zero;
            public bool Run;
            public ProceduralCombatState Combat;
            /// <summary>The combat state at a time, when it changes over the run (an action started part way); else <see cref="Combat"/>.</summary>
            public Func<float, ProceduralCombatState> CombatAt;
            /// <summary>Changes the run's own copy of the game's tunables; null keeps them.</summary>
            public Action<ProceduralHumanoidAnimator> Configure;
            /// <summary>Told where the root is, before each frame's <see cref="CombatAt"/>.</summary>
            public Action<Vector3> Roots;
            /// <summary>When the body floats; null keeps it on the deck.</summary>
            public Func<float, bool> FloatsAt;
            /// <summary>What the game shows the body doing over the run; null stands it.</summary>
            public Func<float, ProceduralPresentation> PresentationAt;
            /// <summary>It floats on a jetpack.</summary>
            public bool Hovers;
            /// <summary>Looks at the body after each frame's tick.</summary>
            public Action<float, ProceduralHumanoidAnimator> Observe;
        }

        public struct Frame
        {
            public float Time;
            public Vector3 AnkleLeft, AnkleRight, ToeLeft, ToeRight, KneeLeft, KneeRight, HipLeft, HipRight;
            public bool SwingLeft, SwingRight, GaitMoving;
            public float DutyFactor, FootYawLeft, FootYawRight;
            public Vector3 Root;
            /// <summary>Where the input means the body to go, as the owner's controller says it.</summary>
            public Vector3 Intent;
            public float RootYaw, PelvisYaw, ChestYaw, HeadYaw;
            /// <summary>Upper leg, lower leg, foot and toes, left then right.</summary>
            public Quaternion[] Legs;
        }

        public sealed class Recording
        {
            public Script Script;
            public float DeltaTime;
            public float RestToeHeight;
            public List<Frame> Frames = new();

            private int First => Mathf.Max(1, Mathf.RoundToInt(Script.Warmup / DeltaTime));

            private IEnumerable<int> Measured() => Enumerable.Range(First, Frames.Count - First);

            /// <summary>Share of measured frames where an ankle is on the floor.</summary>
            public float FootDownShare()
            {
                int down = Measured().Count(i => Mathf.Min(Frames[i].AnkleLeft.y, Frames[i].AnkleRight.y) < AnkleOnFloor);
                return down / (float)Measured().Count();
            }

            /// <summary>
            /// How far the ball of a planted foot trailing the body rises above its standing height, worst case, metres: a foot
            /// dragged along on its toes. A leading foot's toes lift in its heel strike, which does not count.
            /// </summary>
            public float TrailingBallRise()
            {
                float worst = 0f;
                foreach (int i in Measured())
                {
                    Frame f = Frames[i];
                    Vector3 travel = f.Root - Frames[i - 1].Root;
                    if (!f.SwingLeft && Vector3.Dot(f.ToeLeft - f.Root, travel) < 0f)
                    {
                        worst = Mathf.Max(worst, f.ToeLeft.y - RestToeHeight);
                    }

                    if (!f.SwingRight && Vector3.Dot(f.ToeRight - f.Root, travel) < 0f)
                    {
                        worst = Mathf.Max(worst, f.ToeRight.y - RestToeHeight);
                    }
                }

                return worst;
            }

            /// <summary>The largest one-frame turn of a leg bone within a frame of that foot lifting or landing, degrees.</summary>
            public float LiftAndLandingLegStep()
            {
                float worst = 0f;
                foreach (int i in Measured())
                {
                    for (int side = 0; side < 2; side++)
                    {
                        if (!ChangesNear(i, side))
                        {
                            continue;
                        }

                        for (int bone = side * 4; bone < (side * 4) + 4; bone++)
                        {
                            worst = Mathf.Max(worst, Quaternion.Angle(Frames[i - 1].Legs[bone], Frames[i].Legs[bone]));
                        }
                    }
                }

                return worst;
            }

            private bool ChangesNear(int frame, int side)
            {
                for (int i = Mathf.Max(1, frame - 1); i <= Mathf.Min(Frames.Count - 1, frame + 1); i++)
                {
                    bool now = side == 0 ? Frames[i].SwingLeft : Frames[i].SwingRight;
                    bool before = side == 0 ? Frames[i - 1].SwingLeft : Frames[i - 1].SwingRight;
                    if (now != before)
                    {
                        return true;
                    }
                }

                return false;
            }

            /// <summary>Share of measured frames with the two shins' centre lines closer than the ragdoll's capsules allow.</summary>
            public float ShinsCloseShare()
            {
                int close = Measured().Count(i => SegmentDistance(Frames[i].KneeLeft, Frames[i].AnkleLeft, Frames[i].KneeRight, Frames[i].AnkleRight) < ShinClearance);
                return close / (float)Measured().Count();
            }

            /// <summary>The furthest a planted foot turns round on the spot within one stance, degrees.</summary>
            public float LargestStancePivot()
            {
                float worst = 0f;
                float left = 0f;
                float right = 0f;
                foreach (int i in Measured())
                {
                    Frame f = Frames[i];
                    Frame g = Frames[i - 1];
                    left = f.SwingLeft || g.SwingLeft ? 0f : left + Mathf.Abs(Mathf.DeltaAngle(g.FootYawLeft, f.FootYawLeft));
                    right = f.SwingRight || g.SwingRight ? 0f : right + Mathf.Abs(Mathf.DeltaAngle(g.FootYawRight, f.FootYawRight));
                    worst = Mathf.Max(worst, Mathf.Max(left, right));
                }

                return worst;
            }

            /// <summary>Share of leg samples whose knee points more than 25° away from where the foot points.</summary>
            public float KneeOffFootShare()
            {
                int samples = 0;
                int off = 0;
                foreach (int i in Measured())
                {
                    Frame f = Frames[i];
                    Count(KneeToFoot(f.HipLeft, f.KneeLeft, f.AnkleLeft, f.ToeLeft));
                    Count(KneeToFoot(f.HipRight, f.KneeRight, f.AnkleRight, f.ToeRight));
                }

                return samples == 0 ? 0f : off / (float)samples;

                void Count(float angle)
                {
                    if (angle < 0f)
                    {
                        return;
                    }

                    samples++;
                    off += angle > 25f ? 1 : 0;
                }
            }

            /// <summary>When the last foot to move after <paramref name="after"/> seconds landed, seconds later.</summary>
            public float LastStepAfter(float after)
            {
                float last = 0f;
                foreach (Frame frame in Frames)
                {
                    if (frame.Time >= after && (frame.SwingLeft || frame.SwingRight))
                    {
                        last = frame.Time - after + DeltaTime;
                    }
                }

                return last;
            }

            public float PeakHeadYawRate() => PeakRate(f => f.HeadYaw);

            public float PeakPelvisYawRate() => PeakRate(f => f.PelvisYaw);

            private float PeakRate(Func<Frame, float> yaw) =>
                Measured().Max(i => Mathf.Abs(Mathf.DeltaAngle(yaw(Frames[i - 1]), yaw(Frames[i]))) / DeltaTime);

            public float LargestChestPelvisTwist() => Measured().Max(i => Mathf.Abs(Mathf.DeltaAngle(Frames[i].PelvisYaw, Frames[i].ChestYaw)));

            /// <summary>
            /// For turns that start every <paramref name="every"/> seconds: how much sooner the head has turned 45° than the
            /// pelvis has, averaged, milliseconds.
            /// </summary>
            public float HeadLeadMilliseconds(float every)
            {
                float total = 0f;
                int count = 0;
                for (float change = every; change + 1.2f < Frames.Count * DeltaTime; change += every)
                {
                    int from = Mathf.RoundToInt(change / DeltaTime);
                    float head = TimeToTurn(from, f => f.HeadYaw);
                    float pelvis = TimeToTurn(from, f => f.PelvisYaw);
                    if (head >= 0f && pelvis >= 0f)
                    {
                        total += pelvis - head;
                        count++;
                    }
                }

                return count == 0 ? 0f : 1000f * total / count;
            }

            private float TimeToTurn(int from, Func<Frame, float> yaw)
            {
                float start = yaw(Frames[from]);
                for (int i = from + 1; i < from + Mathf.RoundToInt(1.2f / DeltaTime); i++)
                {
                    if (Mathf.Abs(Mathf.DeltaAngle(start, yaw(Frames[i]))) >= 45f)
                    {
                        return (i - from) * DeltaTime;
                    }
                }

                return -1f;
            }
        }

        /// <summary>
        /// Another peer's view of <paramref name="owner"/>'s run: its root from 30 Hz ticks shown <paramref name="latency"/>
        /// seconds late, with the replicated input (as <see cref="MovementIntentCode"/> carries it) or without it.
        /// </summary>
        public Recording Observe(Recording owner, float latency, bool withIntent = true)
        {
            float dt = owner.DeltaTime;
            const float Tick = 1f / 30f;
            int FrameAt(float time) => Mathf.Clamp(Mathf.RoundToInt(time / dt), 0, owner.Frames.Count - 1);
            return Run(owner.Script, 1f / dt, 1f, null, time =>
            {
                // Before the first tick arrives the body stands where it spawned.
                bool arrived = time >= latency;
                float seen = Mathf.Max(0f, time - latency);
                float tick = Mathf.Floor(seen / Tick) * Tick;
                Frame from = owner.Frames[FrameAt(tick)];
                Frame to = owner.Frames[FrameAt(tick + Tick)];
                float share = (seen - tick) / Tick;
                Vector3 intent = Vector3.zero;
                Vector3 sent = arrived ? owner.Frames[FrameAt(seen)].Intent : Vector3.zero;
                bool driven = withIntent && MovementIntentCode.TryDecode(MovementIntentCode.Encode(sent), out intent);
                return (Vector3.Lerp(from.Root, to.Root, share), Mathf.LerpAngle(from.RootYaw, to.RootYaw, share), driven, intent);
            });
        }

        /// <summary>
        /// Runs a script on a fresh body; <paramref name="scale"/> is the character's height morph,
        /// <paramref name="configure"/> changes the body's settings before it starts, and <paramref name="replay"/> moves the
        /// body and sets its intent instead of the driver.
        /// </summary>
        public Recording Run(Script script, float framesPerSecond = 60f, float scale = 1f, Action<ProceduralHumanoidAnimator> configure = null,
            Func<float, (Vector3 position, float yaw, bool hasIntent, Vector3 intent)> replay = null)
        {
            ProceduralHumanoidAnimator body = CreateBody(scale);
            script.Configure?.Invoke(body);
            configure?.Invoke(body);
            float dt = 1f / framesPerSecond;
            ViewerLocomotionDriver driver = new()
            {
                Position = Vector3.zero,
                Yaw = 0f,
                Tuning = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPath).GetComponentInChildren<HumanoidController>(true).Tuning,
            };
            driver.ResetProgram();
            Recording recording = new() { Script = script, DeltaTime = dt };
            Quaternion headOffset = Quaternion.identity;
            ProceduralRig rig = body.Rig;
            Transform[] legs =
            {
                rig.LegLeft.Upper, rig.LegLeft.Lower, rig.LegLeft.End, rig.ToesLeft,
                rig.LegRight.Upper, rig.LegRight.Lower, rig.LegRight.End, rig.ToesRight,
            };

            int count = Mathf.RoundToInt(script.Seconds * framesPerSecond);
            for (int i = 0; i < count; i++)
            {
                float time = i * dt;
                Vector3 position;
                float yaw;
                bool hasIntent = true;
                Vector3 intent;
                if (replay == null)
                {
                    driver.Tick(script.Program, script.Input(time), script.Run, false, 0f, null, dt);
                    (position, yaw, intent) = (driver.Position, driver.Yaw, driver.IntendedVelocity);
                }
                else
                {
                    (position, yaw, hasIntent, intent) = replay(time);
                }

                body.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
                body.BodyState = new ProceduralBodyState
                {
                    Presentation = script.PresentationAt != null ? script.PresentationAt(time) : ProceduralPresentation.Standing,
                    HasIntent = hasIntent,
                    IntendedVelocity = intent,
                    Floating = script.FloatsAt != null && script.FloatsAt(time),
                    Hovering = script.Hovers && script.FloatsAt != null && script.FloatsAt(time),
                };
                script.Roots?.Invoke(position);
                body.Combat = script.CombatAt != null ? script.CombatAt(time) : script.Combat;
                body.Tick(dt);
                script.Observe?.Invoke(time, body);

                if (i == 0)
                {
                    headOffset = Quaternion.Inverse(body.transform.rotation) * rig.Head.rotation;
                    recording.RestToeHeight = Mathf.Min(rig.ToesLeft.position.y, rig.ToesRight.position.y);
                }

                GaitGenerator gait = body.Gait;
                Vector3 headForward = rig.Head.rotation * Quaternion.Inverse(headOffset) * Vector3.forward;
                recording.Frames.Add(new Frame
                {
                    Time = time,
                    AnkleLeft = rig.LegLeft.End.position,
                    AnkleRight = rig.LegRight.End.position,
                    ToeLeft = rig.ToesLeft.position,
                    ToeRight = rig.ToesRight.position,
                    KneeLeft = rig.LegLeft.Lower.position,
                    KneeRight = rig.LegRight.Lower.position,
                    HipLeft = rig.LegLeft.Upper.position,
                    HipRight = rig.LegRight.Upper.position,
                    SwingLeft = gait.Left.IsSwinging,
                    SwingRight = gait.Right.IsSwinging,
                    GaitMoving = gait.IsMoving,
                    DutyFactor = gait.DutyFactor,
                    FootYawLeft = gait.Left.Yaw,
                    FootYawRight = gait.Right.Yaw,
                    Root = position,
                    Intent = intent,
                    RootYaw = yaw,
                    PelvisYaw = AcrossYaw(rig.LegLeft.Upper.position, rig.LegRight.Upper.position),
                    ChestYaw = AcrossYaw(rig.ArmLeft.Upper.position, rig.ArmRight.Upper.position),
                    HeadYaw = Mathf.Atan2(headForward.x, headForward.z) * Mathf.Rad2Deg,
                    Legs = legs.Select(bone => bone.localRotation).ToArray(),
                });
            }

            DestroyBody();
            return recording;
        }

        private ProceduralHumanoidAnimator CreateBody(float scale)
        {
            DestroyBody();
            _human = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HumanPath));
            _human.hideFlags = HideFlags.DontSave;
            foreach (Collider collider in _human.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = false;
            }

            ProceduralHumanoidAnimator body = _human.AddComponent<ProceduralHumanoidAnimator>();
            // Awake does not run for components added outside Play mode.
            typeof(ProceduralHumanoidAnimator).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(body, null);
            // A copy of the game's tunables: a run that changes them leaves the asset alone.
            body.UseSettings(Copy(_settings.Gait), Copy(_settings.Body));
            body.Configure(_settings.KeyPoses, _settings.Actions);
            body.DebugDraw = false;
            body.GroundMask = 1 << FloorLayer;
            if (body.Rig == null)
            {
                throw new InvalidOperationException(body.Problem);
            }

            body.Rig.Armature.localScale *= scale;
            return body;
        }

        private static T Copy<T>(T settings) where T : class, new() => JsonUtility.FromJson<T>(JsonUtility.ToJson(settings));

        private void DestroyBody()
        {
            if (_human != null)
            {
                Object.DestroyImmediate(_human);
                _human = null;
            }
        }

        private static float AcrossYaw(Vector3 left, Vector3 right)
        {
            Vector3 across = right - left;
            Vector3 forward = Vector3.Cross(across, Vector3.up);
            return Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        }

        /// <summary>The angle between where the knee points and where the foot points; -1 when the leg is too straight to say.</summary>
        private static float KneeToFoot(Vector3 hip, Vector3 knee, Vector3 ankle, Vector3 toe)
        {
            Vector3 line = (ankle - hip).normalized;
            Vector3 offset = knee - hip;
            offset -= line * Vector3.Dot(offset, line);
            offset.y = 0f;
            Vector3 foot = toe - ankle;
            foot.y = 0f;
            return offset.magnitude < 0.03f || foot.sqrMagnitude < 1e-6f ? -1f : Vector3.Angle(offset, foot);
        }

        private static float SegmentDistance(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
        {
            Vector3 d1 = q1 - p1;
            Vector3 d2 = q2 - p2;
            Vector3 r = p1 - p2;
            float a = Vector3.Dot(d1, d1);
            float e = Vector3.Dot(d2, d2);
            float f = Vector3.Dot(d2, r);
            float c = Vector3.Dot(d1, r);
            float b = Vector3.Dot(d1, d2);
            float denominator = (a * e) - (b * b);
            float s = denominator > 1e-8f ? Mathf.Clamp01(((b * f) - (c * e)) / denominator) : 0f;
            float t = ((b * s) + f) / e;
            if (t < 0f)
            {
                t = 0f;
                s = Mathf.Clamp01(-c / a);
            }
            else if (t > 1f)
            {
                t = 1f;
                s = Mathf.Clamp01((b - c) / a);
            }

            return Vector3.Distance(p1 + (d1 * s), p2 + (d2 * t));
        }

        private static Vector2 Heading(float degrees) => new(Mathf.Sin(degrees * Mathf.Deg2Rad), Mathf.Cos(degrees * Mathf.Deg2Rad));

        /// <summary>ProceduralBodyScenarios' walk: out and back, each leg's start left out.</summary>
        public static Script OutAndBack() => new() { Name = "OutAndBack", Seconds = 3.2f, Warmup = 0.6f, Input = t => Heading(t < 1.6f ? 0f : 180f) };

        public static Script Reversal(bool run) => new()
        {
            Name = run ? "ReversalRun" : "ReversalWalk",
            Seconds = run ? 12f : 16f,
            Run = run,
            Input = t => Heading(Mathf.Repeat(t, run ? 3f : 4f) < (run ? 1.5f : 2f) ? 0f : 180f),
        };

        public static Script Turns90() => new() { Name = "Turns90", Seconds = 18f, Input = t => Heading(90f * Mathf.Floor(t / 1.5f)) };

        public static Script ZigZag(float halfPeriod) => new()
        {
            Name = $"ZigZag{halfPeriod:0.0}",
            Seconds = 12f,
            Input = t => Heading(Mathf.Repeat(t, halfPeriod * 2f) < halfPeriod ? 45f : -45f),
        };

        public static Script Spin() => new() { Name = "Spin", Seconds = 12f, Input = t => Heading(180f * t) };

        public static Script Program(ViewerProgram program, float seconds, bool run = false, ProceduralCombatState combat = default) => new()
        {
            Name = program.ToString() + (run ? "Run" : string.Empty),
            Program = program,
            Seconds = seconds,
            Run = run,
            Combat = combat,
        };

        /// <summary>The walking scripts on flat ground that turn: where the legs used to go wrong.</summary>
        public static Script[] TurningWalks() => new[] { Reversal(false), Turns90(), ZigZag(0.5f), ZigZag(0.3f), Spin() };
    }
}
