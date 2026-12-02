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
    /// Automation steps for mppm:body-timeline (Documents/architecture/2026-12_body-network-state.md Phase 2, Decision 10):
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
        /// <summary>How far from where it stands the walker looks for that line (metres).</summary>
        private const float SearchRadius = 20f;
        /// <summary>How long the walker keeps looking while its tiles arrive.</summary>
        private const float SearchSeconds = 15f;
        /// <summary>How long after the collapse a viewer keeps recording.</summary>
        private const float AfterCollapseSeconds = 0.5f;
        /// <summary>The most a channel may run ahead of or behind the root: one and a half ticks at 30 (seconds).</summary>
        public const float MaxSkewSeconds = 0.05f;

        private static List<BodyTimelineSkew.Frame> _frames;
        private static string _viewer;
        private static bool _recorded;

        public static bool Handles(string opcode) =>
            opcode is "walk_for_timeline" or "watch_timeline" or "collapse_walker" or "assert_body_timeline";

        public static IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "walk_for_timeline" => Walk(timeoutSeconds),
            "watch_timeline" => Watch("client", WatcherPitch, timeoutSeconds),
            "collapse_walker" => CollapseWalker(timeoutSeconds),
            "assert_body_timeline" => Assert(args, timeoutSeconds),
            _ => throw new InvalidOperationException($"BodyTimelineAutomation has no step {opcode}"),
        };

        /// <summary>
        /// Client: waits for the watcher, stands at aim yaw 0, then walks the clearest straight line with a virtual keyboard,
        /// setting aim yaw from the distance each frame, firing an emote at <see cref="BodyTimelineSkew.ShotDistance"/> and
        /// toggling run at <see cref="BodyTimelineSkew.GaitDistance"/>, until the server collapses the body.
        /// </summary>
        private static IEnumerator Walk(float timeoutSeconds)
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

            // A pure client's tiles stream in around it after it embarks: look again until a line turns up.
            Vector3 spot;
            Key key;
            float searchStart = Time.time;
            while (!TryFindWalk(own, out spot, out key))
            {
                if (Time.time - searchStart > SearchSeconds)
                {
                    throw new InvalidOperationException($"walk_for_timeline: no open {ClearDistance} m straight line with floor within {SearchRadius} m");
                }

                yield return new WaitForSeconds(1f);
            }

            CharacterController controller = own.GetComponent<CharacterController>();
            bool wasEnabled = controller.enabled;
            controller.enabled = false;
            own.transform.position = spot;
            controller.enabled = wasEnabled;
            Debug.Log($"[body-timeline] walker moved from {own.transform.position} to {spot}, walks with {key}");
            body.SubmitAim(0f, WalkerPitch);
            yield return new WaitForSeconds(StandSeconds);

            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                Vector3 origin = own.transform.position;
                bool fired = false;
                bool running = false;
                start = Time.time;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                while (!ragdoll.IsKnockedDown)
                {
                    yield return null;
                    float distance = Flat(own.transform.position - origin).magnitude;
                    if (Time.frameCount % 15 == 0)
                    {
                        Debug.Log($"[body-timeline] walker at {own.transform.position} ({distance:F2} m), facing {own.transform.eulerAngles.y:F0}, keys {string.Join("+", keyboard.allKeys.Where(k => k.isPressed).Select(k => k.keyCode))}");
                    }

                    body.SubmitAim(distance * BodyTimelineSkew.AimDegreesPerMetre, WalkerPitch);
                    if (!fired && distance >= BodyTimelineSkew.ShotDistance)
                    {
                        fired = true;
                        orchestrator.FireLocalTrigger(AnimationTriggerId.Emote);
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

                    if (distance > BodyTimelineSkew.CollapseDistance + 1.5f || Time.time - start > timeoutSeconds)
                    {
                        throw new TimeoutException($"walk_for_timeline: walked {distance:F2} m and the server never collapsed the body");
                    }
                }
            }
            finally
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
            }
        }

        /// <summary>
        /// Server: records the walk as the server shows it, and collapses the walker as its copy passes
        /// <see cref="BodyTimelineSkew.CollapseDistance"/>, then stands it back up.
        /// </summary>
        private static IEnumerator CollapseWalker(float timeoutSeconds)
        {
            Ragdoll walker = null;
            yield return Record("server", timeoutSeconds, (ragdoll, distance) =>
            {
                walker = ragdoll;
                if (distance >= BodyTimelineSkew.CollapseDistance && ragdoll.Presentation == BodyPresentationState.Locomotion)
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
            _viewer = viewer;
            _recorded = false;
            _frames = new List<BodyTimelineSkew.Frame>();
            HumanoidBodyStateMachine walker = null;
            float start = Time.time;
            while (walker == null || Mathf.Abs(Mathf.DeltaAngle(walker.AimYaw, 0f)) > 0.01f)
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
                _frames.Add(new BodyTimelineSkew.Frame
                {
                    Time = Time.time,
                    Distance = distance,
                    AimYaw = walker.AimYaw,
                    Gait = new Vector2(snapshot.MovementVelX, snapshot.MovementVelZ).magnitude,
                    TriggerSequence = walker.TriggerSequence,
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

            _recorded = true;
        }

        /// <summary>
        /// Measures every channel from this peer's recording and reports them all; fails for each channel named in
        /// <paramref name="args"/> (aim, oneshot, gait, presentation) that was not measured or is off by more than
        /// <see cref="MaxSkewSeconds"/>.
        /// </summary>
        private static IEnumerator Assert(string[] args, float timeoutSeconds)
        {
            float start = Time.time;
            while (!_recorded)
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException("assert_body_timeline: nothing recorded here");
                }

                yield return null;
            }

            float[] speeds = BodyTimelineSkew.Speeds(_frames);
            BodyTimelineSkew.Channel[] channels =
            {
                BodyTimelineSkew.Aim(_frames, speeds),
                BodyTimelineSkew.OneShot(_frames, speeds),
                BodyTimelineSkew.Gait(_frames, speeds),
                BodyTimelineSkew.Presentation(_frames, speeds),
            };

            WriteRecording(speeds);
            string report = $"{_viewer} over {_frames.Count} frames: " + string.Join("; ", channels.Select(c => c.ToString()));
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
        /// A floor spot near the body where one movement key walks a straight line of <see cref="ClearDistance"/> with nothing
        /// in the way and floor all along it, searched in rings out to <see cref="SearchRadius"/>.
        /// </summary>
        private static bool TryFindWalk(Entity own, out Vector3 spot, out Key key)
        {
            CharacterController controller = own.GetComponent<CharacterController>();
            Actor camera = SubSystems.Get<CameraSubSystem>().PlayerCamera;
            Vector3 forward = camera != null ? Vector3.Cross(camera.Right, Vector3.up).normalized : Vector3.forward;
            Vector3 right = camera != null ? Vector3.Cross(Vector3.up, camera.Forward).normalized : Vector3.right;
            (Key key, Vector3 direction)[] keys = { (Key.W, forward), (Key.D, right), (Key.S, -forward), (Key.A, -right) };
            Vector3 from = own.transform.position;
            for (float radius = 0f; radius <= SearchRadius; radius += 1f)
            {
                int steps = radius == 0f ? 1 : Mathf.CeilToInt(radius * 4f);
                for (int i = 0; i < steps; i++)
                {
                    float angle = i * Mathf.PI * 2f / steps;
                    Vector3 candidate = from + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                    if (!TryFloor(candidate, from.y, out spot) || Blocked(own, controller, spot, Vector3.zero, 0f))
                    {
                        continue;
                    }

                    foreach ((Key k, Vector3 direction) in keys)
                    {
                        if (!Blocked(own, controller, spot, direction, ClearDistance) && FloorAlong(spot, direction))
                        {
                            key = k;
                            return true;
                        }
                    }
                }
            }

            spot = default;
            key = default;
            return false;
        }

        /// <summary>The floor under <paramref name="point"/> within half a metre of <paramref name="height"/>.</summary>
        private static bool TryFloor(Vector3 point, float height, out Vector3 floor)
        {
            floor = default;
            if (!Physics.Raycast(new Vector3(point.x, height + 1f, point.z), Vector3.down, out RaycastHit hit, 1.5f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            floor = hit.point;
            return Mathf.Abs(floor.y - height) < 0.5f;
        }

        private static bool FloorAlong(Vector3 spot, Vector3 direction)
        {
            for (float d = 0.5f; d <= ClearDistance; d += 0.5f)
            {
                if (!TryFloor(spot + direction * d, spot.y, out Vector3 floor) || Mathf.Abs(floor.y - spot.y) > 0.05f)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Whether the body's capsule, standing at <paramref name="feet"/> and raised clear of the floor, touches anything but
        /// itself there or on the way <paramref name="distance"/> along <paramref name="direction"/>.
        /// </summary>
        private static bool Blocked(Entity own, CharacterController controller, Vector3 feet, Vector3 direction, float distance)
        {
            float radius = controller.radius + 0.1f;
            Vector3 bottom = feet + Vector3.up * (radius + 0.25f);
            Vector3 top = feet + Vector3.up * Mathf.Max(radius + 0.25f, controller.height - radius);
            Collider[] overlaps = Physics.OverlapCapsule(bottom, top, radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (overlaps.Any(c => !c.transform.IsChildOf(own.transform)))
            {
                return true;
            }

            return distance > 0f && Physics.CapsuleCastAll(bottom, top, radius, direction, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Any(hit => !hit.collider.transform.IsChildOf(own.transform));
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
            System.Text.StringBuilder csv = new("time,distance,speed,aim_yaw,gait,trigger_sequence,collapsed\n");
            for (int i = 0; i < _frames.Count; i++)
            {
                BodyTimelineSkew.Frame f = _frames[i];
                csv.Append(FormattableString.Invariant($"{f.Time:F4},{f.Distance:F4},{speeds[i]:F3},{f.AimYaw:F2},{f.Gait:F3},{f.TriggerSequence},{(f.Collapsed ? 1 : 0)}\n"));
            }

            System.IO.File.WriteAllText(System.IO.Path.Combine(folder, $"body-timeline-{_viewer}.csv"), csv.ToString());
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
