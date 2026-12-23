#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using FishNet;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Screens;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:body-timeline (Documents/architecture/systems/body-network.md Phase 2, Decision 10):
    /// a client walks its body in a straight line with real key presses, and ties every channel to how far the root has
    /// walked (<see cref="BodyTimelineSkew"/>): aim yaw follows the distance, a one-shot fires and the gait goes to a run at
    /// fixed distances, and the server collapses it at a fixed distance of its own copy. The server and a second client
    /// record what they show each frame; <c>assert_body_timeline</c> measures each channel's skew against the root and fails
    /// for the channels it names when one is more than <see cref="MaxSkewSeconds"/> off.
    /// </summary>
    public static class BodyTimelineAutomation
    {
        /// <summary>The walker's aim pitch, all through: how the other peers know which body walks (degrees).</summary>
        private const float WalkerPitch = -23f;
        /// <summary>The watching client's aim pitch, so the walker starts only once it watches (degrees).</summary>
        private const float WatcherPitch = -31f;
        /// <summary>How long the walker stands at aim yaw 0 before it walks, so every peer sees where it stood.</summary>
        private const float StandSeconds = 1.5f;
        /// <summary>How long a viewer waits after it first sees the walker stand before it takes that as the start.</summary>
        private const float SettleSeconds = 0.75f;
        /// <summary>The straight, clear line the walker needs: the walk, the collapse's slide and some room (metres).</summary>
        private const float ClearDistance = 5f;
        /// <summary>
        /// A walker asks the server to place it with aim yaw this minus the way its W key walks (so at most this); 0 says it
        /// stands placed (degrees).
        /// </summary>
        private const float PlaceMeYaw = -1000f;
        /// <summary>How long after the collapse a viewer keeps recording.</summary>
        private const float AfterCollapseSeconds = 0.5f;
        /// <summary>The most a channel may run ahead of or behind the root: one and a half ticks at 30 (seconds).</summary>
        public const float MaxSkewSeconds = 0.05f;
        /// <summary>
        /// mppm:running-fall: the most a running owner's root may fall back when the server's <c>Down</c> reconcile holds it
        /// (metres). A regression guard, not a feel target: at 75 ms each way and 3.8 m/s it fell back 1.2-1.7 m (2026-12-05),
        /// about 0.3-0.4 s of lead over the server's copy.
        /// </summary>
        private const float MaxFallJump = 2f;

        private static List<BodyTimelineSkew.Frame> Frames;
        private static string Viewer;
        private static bool Recorded;
        /// <summary>The walker's last walk: how far its root fell back from its farthest, or -1 before one ends in a fall.</summary>
        private static string FallJumpReport;
        private static float FallJump = -1f;

        public static bool Handles(string opcode) =>
            opcode is "walk_for_timeline" or "watch_timeline" or "collapse_walker" or "assert_body_timeline" or "assert_fall_jump";

        public static IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "walk_for_timeline" => Walk(timeoutSeconds),
            "watch_timeline" => Watch("client", WatcherPitch, timeoutSeconds),
            "collapse_walker" => CollapseWalker(args.Length > 0 ? float.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture) : BodyTimelineSkew.CollapseDistance, timeoutSeconds),
            "assert_body_timeline" => Assert(args, timeoutSeconds),
            "assert_fall_jump" => AssertFallJump(),
            _ => throw new InvalidOperationException($"BodyTimelineAutomation has no step {opcode}"),
        };

        /// <summary>
        /// Client: waits for the watcher, stands at aim yaw 0, then walks the clearest straight line with a virtual keyboard,
        /// setting aim yaw from the distance each tick, firing an emote at <see cref="BodyTimelineSkew.ShotDistance"/> and
        /// toggling run at <see cref="BodyTimelineSkew.GaitDistance"/>, until the server collapses the body.
        /// </summary>
        private static IEnumerator Walk(float timeoutSeconds)
        {
            // The keys walk along the camera, and a scripted player's camera turns now and then: hold it still for the walk.
            CameraFollow follow = SubSystems.Get<CameraSubSystem>().PlayerCamera is { } camera ? camera.GetComponent<CameraFollow>() : null;
            bool wasEnabled = follow != null && follow.enabled;
            if (follow != null)
            {
                follow.enabled = false;
            }

            try
            {
                yield return WalkWithStillCamera(timeoutSeconds);
            }
            finally
            {
                if (follow != null)
                {
                    follow.enabled = wasEnabled;
                }
            }
        }

        private static IEnumerator WalkWithStillCamera(float timeoutSeconds)
        {
            Entity own = OwnBody();
            HumanoidBodyStateMachine body = own.GetComponent<HumanoidBodyStateMachine>();
            Ragdoll ragdoll = own.GetComponent<Ragdoll>();
            AnimationOrchestrator orchestrator = own.GetComponent<AnimationOrchestrator>();

            float start = Time.time;
            while (!AnyOther(own, WatcherPitch))
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException("walk_for_timeline: no watcher");
                }

                yield return null;
            }

            // The server has the whole map (a pure client's tiles stream in), so it picks open floor and puts the body
            // there, facing the way to walk. The keys walk along the camera, so the walker tells it which ways they go.
            Vector3 before = own.transform.position;
            body.SubmitAim(PlaceMeYaw - WalkLineFinder.KeyYaw(), WalkerPitch);
            while (Flat(own.transform.position - before).magnitude < 0.5f)
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException("walk_for_timeline: the server never placed the walker");
                }

                yield return null;
            }

            // The server picked a line along the W key; the facing it set may not survive the frame it lands in.
            Vector3 spot = own.transform.position;
            const Key key = Key.W;
            yield return new WaitForSeconds(0.3f);

            Debug.Log($"[body-timeline] walker placed at {spot}, facing {own.transform.eulerAngles.y:F0}, walks with {key}");
            body.SubmitAim(0f, WalkerPitch);
            yield return new WaitForSeconds(StandSeconds);

            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            Vector3 origin = own.transform.position;
            // The aim and the one-shot follow the distance the step reached, set on the tick right after the step (the
            // controller hears the tick first), so what is sent after it carries them with a root of the same tick. Between
            // ticks the root is drawn up to a tick behind the step (body network state P4.1).
            bool fired = false;
            Action aimOnTick = () =>
            {
                float stepped = Flat(own.transform.position - origin).magnitude;
                body.SubmitAim(stepped * BodyTimelineSkew.AimDegreesPerMetre, WalkerPitch);
                if (!fired && stepped >= BodyTimelineSkew.ShotDistance)
                {
                    fired = true;
                    orchestrator.FireLocalTrigger(AnimationTriggerId.Emote);
                }
            };
            InstanceFinder.TimeManager.OnTick += aimOnTick;
            try
            {
                bool running = false;
                // running-fall: the farthest the root got, and the most it fell back from there (the server's reconcile pulls
                // a running owner back to its copy when it holds the body down), with the speed it ran at before.
                float peak = 0f;
                float runSpeed = 0f;
                float fellBack = 0f;
                FallJump = -1f;
                float lastDistance = 0f;
                float lastProgress = Time.time;
                start = Time.time;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                while (!ragdoll.IsKnockedDown)
                {
                    yield return null;
                    float distance = Flat(own.transform.position - origin).magnitude;
                    if (distance > peak)
                    {
                        runSpeed = Mathf.Lerp(runSpeed, (distance - peak) / Mathf.Max(Time.deltaTime, 0.001f), 0.2f);
                        peak = distance;
                    }

                    fellBack = Mathf.Max(fellBack, peak - distance);
                    if (Time.frameCount % 15 == 0)
                    {
                        Debug.Log($"[body-timeline] walker at {own.transform.position} ({distance:F2} m), facing {own.transform.eulerAngles.y:F0}, keys {string.Join("+", keyboard.allKeys.Where(k => k.isPressed).Select(k => k.keyCode))}");
                    }

                    if (!running && distance >= BodyTimelineSkew.GaitDistance)
                    {
                        running = true;
                        InputSystem.QueueStateEvent(keyboard, new KeyboardState(key, Key.CapsLock));
                    }
                    else if (running)
                    {
                        InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                    }

                    if (distance > lastDistance + 0.01f)
                    {
                        lastDistance = distance;
                        lastProgress = Time.time;
                    }
                    else if (Time.time - lastProgress > 1f)
                    {
                        throw new InvalidOperationException($"walk_for_timeline: stuck at {distance:F2} m; ahead: {WalkLineFinder.Ahead(own, Flat(own.transform.forward).normalized)}");
                    }

                    if (distance > BodyTimelineSkew.CollapseDistance + 1.5f || Time.time - start > timeoutSeconds)
                    {
                        throw new TimeoutException($"walk_for_timeline: walked {distance:F2} m and the server never collapsed the body");
                    }
                }

                FallJump = fellBack;
                FallJumpReport = $"owner's root fell back {FallJump * 100f:F1} cm from its farthest ({peak:F2} m) when the server held it down, running at about {runSpeed:F2} m/s";
                Debug.Log($"[body-timeline] {FallJumpReport}");
            }
            finally
            {
                InstanceFinder.TimeManager.OnTick -= aimOnTick;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
            }
        }

        /// <summary>
        /// Server: records the walk as the server shows it, and collapses the walker as its copy passes
        /// <see cref="BodyTimelineSkew.CollapseDistance"/> (or <paramref name="collapseAt"/>: under latency the owner runs a
        /// metre or more ahead of the server's copy, and the line is only <see cref="ClearDistance"/> long), then stands it back up.
        /// </summary>
        private static IEnumerator CollapseWalker(float collapseAt, float timeoutSeconds)
        {
            yield return PlaceWalker(timeoutSeconds);
            Ragdoll walker = null;
            yield return Record("server", timeoutSeconds, (ragdoll, distance) =>
            {
                walker = ragdoll;
                if (distance >= collapseAt && ragdoll.Presentation == BodyPresentationState.Locomotion)
                {
                    ragdoll.ServerSetPresentation(BodyPresentationState.Collapsed);
                }
            });

            yield return new WaitForSeconds(1.5f);
            if (walker != null && walker.IsKnockedDown)
            {
                walker.ServerRecover();
            }
        }

        /// <summary>
        /// Walker: its root may fall back no more than <see cref="MaxFallJump"/> from the farthest it got before the server held
        /// it down for the collapse (#1630 review).
        /// </summary>
        private static IEnumerator AssertFallJump()
        {
            if (FallJump < 0f)
            {
                throw new InvalidOperationException("assert_fall_jump: the walker never fell");
            }

            TestSignal.Emit(OwnBody(), "RunningFallJump", FallJumpReport);
            if (FallJump > MaxFallJump)
            {
                throw new InvalidOperationException($"a running owner's fall jumps too far: {FallJumpReport}");
            }

            yield break;
        }

        /// <summary>Client: tells the walker it watches, then records the walk as this client shows it.</summary>
        private static IEnumerator Watch(string viewer, float pitch, float timeoutSeconds)
        {
            Entity own = OwnBody();
            own.GetComponent<HumanoidBodyStateMachine>().SubmitAim(own.transform.eulerAngles.y, pitch);
            yield return Record(viewer, timeoutSeconds, null);
        }

        /// <summary>
        /// Finds the walker, takes where it stands at aim yaw 0 as the start, and records each frame at its end until the
        /// body has shown collapsed for <see cref="AfterCollapseSeconds"/>. <paramref name="perFrame"/> runs each frame with
        /// the root's distance.
        /// </summary>
        private static IEnumerator Record(string viewer, float timeoutSeconds, Action<Ragdoll, float> perFrame)
        {
            Viewer = viewer;
            Recorded = false;
            Frames = new List<BodyTimelineSkew.Frame>();
            HumanoidBodyStateMachine walker = null;
            float start = Time.time;
            // The raw value, not an angle: a placement request is a multiple of 360 away from 0 now and then.
            while (walker == null || Mathf.Abs(walker.AimYaw) > 0.01f)
            {
                walker = FindWalker();
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"body timeline ({viewer}): no walker stood ready");
                }

                yield return null;
            }

            yield return new WaitForSeconds(SettleSeconds);
            Transform root = walker.transform;
            Ragdoll ragdoll = walker.GetComponent<Ragdoll>();
            Vector3 origin = root.position;
            WaitForEndOfFrame endOfFrame = new();
            float collapsedAt = -1f;
            start = Time.time;
            while (collapsedAt < 0f || Time.time - collapsedAt < AfterCollapseSeconds)
            {
                yield return endOfFrame;
                if (walker == null)
                {
                    throw new InvalidOperationException($"body timeline ({viewer}): the walker despawned");
                }

                float distance = Flat(root.position - origin).magnitude;
                BodyAnimationSnapshot snapshot = walker.Snapshot;
                bool collapsed = ragdoll.Presentation != BodyPresentationState.Locomotion;
                Frames.Add(new BodyTimelineSkew.Frame
                {
                    Time = Time.time,
                    Distance = distance,
                    // The aim the body is drawn with: on the server, walker.AimYaw is the newest, for gameplay.
                    AimYaw = snapshot.AimYaw,
                    Gait = new Vector2(snapshot.MovementVelX, snapshot.MovementVelZ).magnitude,
                    OneShotsApplied = walker.OneShotsApplied,
                    Collapsed = collapsed,
                });
                perFrame?.Invoke(ragdoll, distance);
                if (collapsed && collapsedAt < 0f)
                {
                    collapsedAt = Time.time;
                }

                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"body timeline ({viewer}): the walker never collapsed (walked {distance:F2} m)");
                }
            }

            Recorded = true;
        }

        /// <summary>
        /// Measures every channel from this peer's recording and reports them all; fails for each channel named in
        /// <paramref name="args"/> (aim, oneshot, gait, presentation) that was not measured or is off by more than
        /// <see cref="MaxSkewSeconds"/>.
        /// </summary>
        private static IEnumerator Assert(string[] args, float timeoutSeconds)
        {
            float start = Time.time;
            while (!Recorded)
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException("assert_body_timeline: nothing recorded here");
                }

                yield return null;
            }

            float[] speeds = BodyTimelineSkew.Speeds(Frames);
            BodyTimelineSkew.Channel[] channels =
            {
                BodyTimelineSkew.Aim(Frames, speeds),
                BodyTimelineSkew.OneShot(Frames),
                BodyTimelineSkew.Gait(Frames, speeds),
                BodyTimelineSkew.Presentation(Frames),
            };

            WriteRecording(speeds);
            // A stalled viewer (a locked screen, a busy machine) measures its own frames: the longest one tells that from a skew.
            float longest = Frames.Zip(Frames.Skip(1), (a, b) => b.Time - a.Time).DefaultIfEmpty(0f).Max();
            string report = $"{Viewer} over {Frames.Count} frames (longest {longest * 1000f:F0} ms): " + string.Join("; ", channels.Select(c => c.ToString()));
            TestSignal.Emit(null, "BodyTimelineMeasured", report);
            List<string> failed = new();
            foreach (string name in args ?? Array.Empty<string>())
            {
                BodyTimelineSkew.Channel channel = channels.FirstOrDefault(c => c.Name == name);
                if (channel.Name == null)
                {
                    throw new ArgumentException($"assert_body_timeline: no channel {name}");
                }

                if (!channel.Measured || Mathf.Abs(channel.WorstSeconds) > MaxSkewSeconds)
                {
                    failed.Add(name);
                }
            }

            if (failed.Count > 0)
            {
                throw new InvalidOperationException($"body channels off the root's tick ({string.Join(", ", failed)}) as the {report}");
            }
        }

        /// <summary>
        /// Server: once the walker asks (aim yaw <see cref="PlaceMeYaw"/>) and the watcher watches, finds open floor near it
        /// with a clear straight line along its W key, and puts the walker there facing along it.
        /// </summary>
        private static IEnumerator PlaceWalker(float timeoutSeconds)
        {
            float start = Time.time;
            HumanoidBodyStateMachine walker = null;
            while (walker == null || walker.AimYaw > PlaceMeYaw + 1f || !AnyOther(null, WatcherPitch))
            {
                walker = FindWalker();
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException("collapse_walker: no walker asked to be placed");
                }

                yield return null;
            }

            Entity body = walker.GetComponent<Entity>();
            float keyYaw = PlaceMeYaw - walker.AimYaw;
            if (!WalkLineFinder.TryFindWalk(body, keyYaw, ClearDistance, out Vector3 spot, out float yaw, out string rejected))
            {
                throw new InvalidOperationException(
                    $"collapse_walker: no open {ClearDistance} m straight line with floor within {WalkLineFinder.SearchRadius} m of {body.transform.position} ({rejected})");
            }

            Debug.Log($"[body-timeline] server places the walker at {spot}, facing {yaw}");
            BodyMover.ServerTeleport(walker.gameObject, spot, Quaternion.Euler(0f, yaw, 0f));
        }

        private static HumanoidBodyStateMachine FindWalker()
        {
            foreach (Entity player in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (player != null && player.TryGetComponent(out HumanoidBodyStateMachine body) && Mathf.Abs(body.AimPitch - WalkerPitch) < 0.5f)
                {
                    return body;
                }
            }

            return null;
        }

        private static bool AnyOther(Entity own, float pitch)
        {
            foreach (Entity player in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (player != null && player != own && player.TryGetComponent(out HumanoidBodyStateMachine body) && Mathf.Abs(body.AimPitch - pitch) < 0.5f)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Keeps this peer's frames as Temp/mppm-automation/body-timeline-&lt;viewer&gt;.csv, for reading a red run.</summary>
        private static void WriteRecording(float[] speeds)
        {
            string folder = SS3D.Application.MultiplayerPlayModePlayer.ResultDirectory;
            System.IO.Directory.CreateDirectory(folder);
            System.Text.StringBuilder csv = new("time,distance,speed,aim_yaw,gait,one_shots,collapsed\n");
            for (int i = 0; i < Frames.Count; i++)
            {
                BodyTimelineSkew.Frame f = Frames[i];
                csv.Append(FormattableString.Invariant($"{f.Time:F4},{f.Distance:F4},{speeds[i]:F3},{f.AimYaw:F2},{f.Gait:F3},{f.OneShotsApplied},{(f.Collapsed ? 1 : 0)}\n"));
            }

            System.IO.File.WriteAllText(System.IO.Path.Combine(folder, $"body-timeline-{Viewer}.csv"), csv.ToString());
        }

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

        private static Entity OwnBody()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity))
            {
                throw new InvalidOperationException("No owned body");
            }

            return entity;
        }
    }
}
