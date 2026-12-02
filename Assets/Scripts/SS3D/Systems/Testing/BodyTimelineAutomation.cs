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
        /// <summary>How far the walker's line keeps from any other body (metres).</summary>
        private const float BodyClearance = 1.5f;
        /// <summary>How far from where it stands the walker looks for that line (metres).</summary>
        private const float SearchRadius = 20f;
        /// <summary>
        /// A walker asks the server to place it with aim yaw this minus the way its W key walks (so at most this); 0 says it
        /// stands placed (degrees).
        /// </summary>
        private const float PlaceMeYaw = -1000f;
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
            body.SubmitAim(PlaceMeYaw - KeyYaw(), WalkerPitch);
            while (Flat(own.transform.position - before).magnitude < 0.5f)
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException("walk_for_timeline: the server never placed the walker");
                }

                yield return null;
            }

            // Read the facing the frame it lands: an idle body turns back to its own heading after.
            Vector3 spot = own.transform.position;
            Key key = KeyAlong(Flat(own.transform.forward).normalized, out float alignment);
            yield return new WaitForSeconds(0.3f);
            if (alignment < 0.95f)
            {
                Actor camera = SubSystems.Get<CameraSubSystem>().PlayerCamera;
                throw new InvalidOperationException($"walk_for_timeline: no movement key walks the way the body faces (best {alignment:F2}; "
                    + $"facing {own.transform.eulerAngles.y:F0}, camera forward {(camera != null ? Quaternion.LookRotation(Flat(camera.Forward)).eulerAngles.y : float.NaN):F0})");
            }

            Debug.Log($"[body-timeline] walker placed at {spot}, facing {own.transform.eulerAngles.y:F0}, walks with {key}");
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
                float lastDistance = 0f;
                float lastProgress = Time.time;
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

                    if (distance > lastDistance + 0.01f)
                    {
                        lastDistance = distance;
                        lastProgress = Time.time;
                    }
                    else if (Time.time - lastProgress > 1f)
                    {
                        throw new InvalidOperationException($"walk_for_timeline: stuck at {distance:F2} m; ahead: {Ahead(own, Flat(own.transform.forward).normalized)}");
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
            yield return PlaceWalker(timeoutSeconds);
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
        /// Server: once the walker asks (aim yaw <see cref="PlaceMeYaw"/>) and the watcher watches, finds open floor near it
        /// with a clear straight line along one of its movement keys, and puts the walker there facing along it.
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
            if (!TryFindWalk(body, keyYaw, out Vector3 spot, out float yaw, out string rejected))
            {
                throw new InvalidOperationException(
                    $"collapse_walker: no open {ClearDistance} m straight line with floor within {SearchRadius} m of {body.transform.position} ({rejected})");
            }

            Debug.Log($"[body-timeline] server places the walker at {spot}, facing {yaw}");
            walker.GetComponent<Ragdoll>().ServerPlaceStanding(spot, yaw);
        }

        /// <summary>
        /// A floor spot at least a metre from the body where a straight line of <see cref="ClearDistance"/> along one of the
        /// walker's movement keys (<paramref name="keyYaw"/> and its quarter turns) has nothing in the way and floor all along it, searched in rings out to <see cref="SearchRadius"/>.
        /// </summary>
        private static bool TryFindWalk(Entity own, float keyYaw, out Vector3 spot, out float yaw, out string rejected)
        {
            int noFloor = 0, standing = 0, line = 0, floorAlong = 0, bodies = 0;
            CharacterController controller = own.GetComponent<CharacterController>();
            Vector3 from = own.transform.position;
            for (float radius = 1f; radius <= SearchRadius; radius += 1f)
            {
                int steps = Mathf.CeilToInt(radius * 4f);
                for (int i = 0; i < steps; i++)
                {
                    float angle = i * Mathf.PI * 2f / steps;
                    Vector3 candidate = from + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                    if (!TryFloor(candidate, from.y, out spot))
                    {
                        noFloor++;
                        continue;
                    }

                    if (Blocked(own, controller, spot, Vector3.zero, 0f))
                    {
                        standing++;
                        continue;
                    }

                    for (yaw = keyYaw; yaw < keyYaw + 360f; yaw += 90f)
                    {
                        Vector3 direction = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                        if (Blocked(own, controller, spot, direction, ClearDistance))
                        {
                            line++;
                        }
                        else if (!FloorAlong(spot, direction))
                        {
                            floorAlong++;
                        }
                        else if (!ClearOfOtherBodies(own, spot, direction))
                        {
                            bodies++;
                        }
                        else
                        {
                            rejected = null;
                            return true;
                        }
                    }
                }
            }

            spot = default;
            yaw = 0f;
            rejected = $"no floor {noFloor}, no room to stand {standing}, line blocked {line}, floor gap {floorAlong}, near a body {bodies}";
            return false;
        }

        /// <summary>The world yaw the W key walks along: the camera's forward, flat (degrees, 0 to 360).</summary>
        private static float KeyYaw()
        {
            Actor camera = SubSystems.Get<CameraSubSystem>().PlayerCamera;
            Vector3 forward = camera != null ? Vector3.Cross(camera.Right, Vector3.up).normalized : Vector3.forward;
            return Quaternion.LookRotation(forward).eulerAngles.y;
        }

        /// <summary>The movement key whose direction lies closest to <paramref name="direction"/>, and how close (a dot product).</summary>
        private static Key KeyAlong(Vector3 direction, out float alignment)
        {
            Actor camera = SubSystems.Get<CameraSubSystem>().PlayerCamera;
            Vector3 forward = camera != null ? Vector3.Cross(camera.Right, Vector3.up).normalized : Vector3.forward;
            Vector3 right = camera != null ? Vector3.Cross(Vector3.up, camera.Forward).normalized : Vector3.right;
            (Key key, Vector3 along)[] keys = { (Key.W, forward), (Key.D, right), (Key.S, -forward), (Key.A, -right) };
            Key best = Key.W;
            alignment = -2f;
            foreach ((Key key, Vector3 along) in keys)
            {
                float dot = Vector3.Dot(along, direction);
                if (dot > alignment)
                {
                    alignment = dot;
                    best = key;
                }
            }

            return best;
        }

        /// <summary>
        /// The floor under <paramref name="point"/> within a metre of <paramref name="height"/>: the body's own height can sit
        /// a little off the deck (a server copy mid-step), so the ray starts well above it.
        /// </summary>
        private static bool TryFloor(Vector3 point, float height, out Vector3 floor)
        {
            floor = default;
            if (!Physics.Raycast(new Vector3(point.x, height + 1.5f, point.z), Vector3.down, out RaycastHit hit, 2.5f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                return false;
            }

            floor = hit.point;
            return Mathf.Abs(floor.y - height) < 1f;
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
            int mask = CollidesWith(own.gameObject.layer);
            Collider[] overlaps = Physics.OverlapCapsule(bottom, top, radius, mask, QueryTriggerInteraction.Ignore);
            if (overlaps.Any(c => !c.transform.IsChildOf(own.transform)))
            {
                return true;
            }

            return distance > 0f && Physics.CapsuleCastAll(bottom, top, radius, direction, distance, mask, QueryTriggerInteraction.Ignore)
                .Any(hit => !hit.collider.transform.IsChildOf(own.transform));
        }

        /// <summary>
        /// Whether the line keeps <see cref="BodyClearance"/> from every other body: a remote body's colliders on a client
        /// don't always answer a physics query, but its bones still stop a walk.
        /// </summary>
        private static bool ClearOfOtherBodies(Entity own, Vector3 spot, Vector3 direction)
        {
            foreach (Entity player in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (player == null || player == own)
                {
                    continue;
                }

                Vector3 offset = Flat(player.transform.position - spot);
                float along = Mathf.Clamp(Vector3.Dot(offset, direction), 0f, ClearDistance);
                if ((offset - direction * along).magnitude < BodyClearance)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>The layers a body on <paramref name="layer"/> collides with: what can stop its CharacterController.</summary>
        private static int CollidesWith(int layer)
        {
            int mask = 0;
            for (int other = 0; other < 32; other++)
            {
                if (!Physics.GetIgnoreLayerCollision(layer, other))
                {
                    mask |= 1 << other;
                }
            }

            return mask;
        }

        /// <summary>What lies just ahead of a walker that has stopped: for the log of a red run.</summary>
        private static string Ahead(Entity own, Vector3 direction)
        {
            CharacterController controller = own.GetComponent<CharacterController>();
            Vector3 feet = own.transform.position;
            Vector3 bottom = feet + Vector3.up * (controller.radius + 0.05f);
            Vector3 top = feet + Vector3.up * (controller.height - controller.radius);
            return string.Join(", ", Physics.CapsuleCastAll(bottom, top, controller.radius, direction, 1f, CollidesWith(own.gameObject.layer), QueryTriggerInteraction.Ignore)
                .Where(hit => !hit.collider.transform.IsChildOf(own.transform))
                .Select(hit => $"{hit.collider.name} (layer {LayerMask.LayerToName(hit.collider.gameObject.layer)}) at {hit.distance:F2} m"));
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
