using FishNet;
using FishNet.Managing.Predicting;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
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
    /// Automation steps for mppm:head-look (Documents/design/main-hud.md §7): one player holds the right button with a virtual
    /// mouse and looks round, and the other checks what its own screen shows of that body. A spot to the side turns only the
    /// head, one further round turns the whole body after it, letting go brings the head back, and a body that kneels at its
    /// work stays on it however far round the cursor is. Run once with the client looking and once with the host.
    /// </summary>
    public sealed class HeadLookAutomation : IRemoteProofSteps
    {
        private const string Host = "host";
        private const string Client = "client";

        /// <summary>A spot the head and torso reach, inside <see cref="HeadLookRules.BodyTurnBearing"/> (degrees right of the facing).</summary>
        private const float AsideBearing = 35f;

        /// <summary>A spot the body has to turn for (degrees right of the facing).</summary>
        private const float RoundBearing = 120f;

        /// <summary>How far from the body each spot is, metres: past <see cref="HeadLookRules.MinBodyTurnDistance"/>, inside the room.</summary>
        private const float SpotDistance = 1.4f;

        /// <summary>How long each spot is held for the other player to read, seconds.</summary>
        private const float ShowSeconds = 2.5f;

        /// <summary>How long a kneeling body is watched for a turn it must not make, seconds.</summary>
        private const float KneelWatchSeconds = 1.5f;

        /// <summary>The most a body that must stay put may turn, degrees.</summary>
        private const float MaxStill = 2f;

        /// <summary>The least the watcher must see the head turn for a spot to the side, degrees.</summary>
        private const float MinHeadTurn = 15f;

        /// <summary>How near its rest a head let go of must come, degrees (idle breathing sways it a little).</summary>
        private const float MaxHeadRest = 6f;

        /// <summary>How far past <see cref="HeadLookRules.BodyTurnBearing"/> the spot may still be once the body has turned, degrees.</summary>
        private const float LeashSlack = 5f;

        /// <summary>The most a reconcile may turn the looking owner's body: it and the server step the same turn (degrees).</summary>
        private const float MaxCorrection = 1f;

        // The test room's main room is 5 x 5 m round (0, -1): every spot is open floor, and the watcher stands clear of them all.
        private static readonly Vector3 LookerSpot = new(0f, 0f, -1f);
        private static readonly Vector3 WatcherSpot = new(-1.9f, 0f, 0.9f);

        public bool Handles(string opcode) => opcode is "look_meet" or "look_around" or "assert_look_seen";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "look_meet" => Meet(args[0]),
            "look_around" => LookAround(timeoutSeconds),
            "assert_look_seen" => Watch(timeoutSeconds),
            _ => throw new InvalidOperationException($"HeadLookAutomation has no step {opcode}"),
        };

        /// <summary>Server: stands the player who looks (<c>host</c> or <c>client</c>) in the middle and the other aside.</summary>
        private static IEnumerator Meet(string looker)
        {
            if (looker is not (Host or Client))
            {
                throw new InvalidOperationException($"look_meet takes {Host} or {Client}, not {looker}");
            }

            StandAt(OwnBody(), looker == Host ? LookerSpot : WatcherSpot);
            StandAt(OtherBody(), looker == Host ? WatcherSpot : LookerSpot);
            yield break;
        }

        /// <summary>The player who looks: holds the button to the side, then far round, lets go, and looks round again kneeling.</summary>
        private static IEnumerator LookAround(float timeoutSeconds)
        {
            Entity own = OwnBody();
            Transform root = own.transform;
            Hands hands = own.GetComponent<Hands>();
            HumanoidBodyStateMachine body = own.GetComponent<HumanoidBodyStateMachine>();
            bool server = InstanceFinder.IsServerStarted;
            yield return Wait(() => IsAt(root, LookerSpot) && IsAt(OtherBody().transform, WatcherSpot), timeoutSeconds, "look_around: the placing");
            yield return new WaitForSeconds(1f);

            using VirtualMouse mouse = new();
            using TurnCorrections corrections = new(root);

            float facing = root.eulerAngles.y;
            yield return mouse.Hold(SpotAt(root, AsideBearing), ShowSeconds);
            Expect(hands.TryGetLookPoint(out Vector3 point), "the held button does not look (a press over a panel, or the wrong intent?)");
            Expect(Turned(facing, root) <= MaxStill, $"the body turned {Turned(facing, root):F1}° for a spot {AsideBearing}° round");

            yield return mouse.Hold(SpotAt(root, RoundBearing), ShowSeconds);
            hands.TryGetLookPoint(out point);
            Expect(Mathf.Abs(Bearing(root, point)) <= HeadLookRules.BodyTurnBearing + LeashSlack,
                $"the body stopped with the spot {Bearing(root, point):F0}° round");

            yield return mouse.Release();
            yield return new WaitForSeconds(ShowSeconds);
            Expect(!hands.TryGetLookPoint(out _), "the look goes on after the button let go");

            // The server kneels the body: this host itself, or the one that watches this client.
            if (server)
            {
                body.SetInteractKneel(true);
            }

            yield return Wait(() => body.Snapshot.InteractKneel, timeoutSeconds, "look_around: the kneel");
            yield return new WaitForSeconds(0.5f);
            facing = root.eulerAngles.y;
            Vector3 spot = SpotAt(root, RoundBearing);
            float kneltAt = Time.time;
            float strayed = 0f;
            while (body.Snapshot.InteractKneel)
            {
                yield return mouse.Hold(spot, 0f);
                strayed = Mathf.Max(strayed, body.Snapshot.InteractKneel ? Turned(facing, root) : 0f);
                if (server && Time.time - kneltAt > ShowSeconds)
                {
                    Expect(hands.TryGetLookPoint(out _), "the held button does not look while the body kneels");
                    body.SetInteractKneel(false);
                }

                Expect(Time.time - kneltAt < timeoutSeconds, "the kneel never ended");
            }

            Expect(strayed <= MaxStill, $"the body turned {strayed:F1}° off its work while it knelt");
            yield return mouse.Hold(spot, ShowSeconds);
            hands.TryGetLookPoint(out point);
            Expect(Mathf.Abs(Bearing(root, point)) <= HeadLookRules.BodyTurnBearing + LeashSlack,
                $"up again, the body stopped with the spot {Bearing(root, point):F0}° round");
            yield return mouse.Release();
            yield return new WaitForSeconds(1f);

            TestSignal.Emit(nameof(HeadLookAutomation), "LookedAround", $"knelt {strayed:F2}° off; {corrections}");
            Expect(corrections.Worst <= MaxCorrection, $"the server turned the body differently: {corrections}");
        }

        /// <summary>The other player: what this process shows of the body that looks, step by step. The server's copy kneels it.</summary>
        private static IEnumerator Watch(float timeoutSeconds)
        {
            Transform root = null;
            yield return Wait(() => IsAt(root = OtherBody().transform, LookerSpot), timeoutSeconds, "assert_look_seen: the placing");
            Hands hands = root.GetComponent<Hands>();
            HumanoidBodyStateMachine body = root.GetComponent<HumanoidBodyStateMachine>();
            bool kneels = InstanceFinder.IsServerStarted && !body.IsOwner;
            yield return new WaitForSeconds(0.7f);

            HeadTurn head = new(root);
            float facing = root.eulerAngles.y;
            Vector3 point = default;
            Func<string> shown = () => hands.TryGetLookPoint(out point)
                ? $"spot {Bearing(root, point):F0}° round, head {head.Yaw:F0}°, body turned {Turned(facing, root):F0}°, kneeling {body.Snapshot.InteractKneel}"
                : $"no look, head {head.Yaw:F0}°, body turned {Turned(facing, root):F0}°, kneeling {body.Snapshot.InteractKneel}";

            yield return Wait(() => hands.TryGetLookPoint(out point) && head.Yaw >= MinHeadTurn, timeoutSeconds, "the head to turn to a spot aside", shown);
            Expect(Turned(facing, root) <= MaxStill, $"the body turned for a spot aside: {shown()}");
            string aside = shown();

            yield return Wait(() => hands.TryGetLookPoint(out point) && Turned(facing, root) >= RoundBearing - HeadLookRules.BodyTurnBearing - LeashSlack
                && Mathf.Abs(Bearing(root, point)) <= HeadLookRules.BodyTurnBearing + LeashSlack, timeoutSeconds, "the body to turn after a spot far round", shown);
            string round = shown();

            yield return Wait(() => !hands.TryGetLookPoint(out _) && Mathf.Abs(head.Yaw) <= MaxHeadRest, timeoutSeconds, "the head to come back", shown);

            if (kneels)
            {
                body.SetInteractKneel(true);
            }

            yield return Wait(() => body.Snapshot.InteractKneel && hands.TryGetLookPoint(out point), timeoutSeconds, "a look while it kneels", shown);
            facing = root.eulerAngles.y;
            float strayed = 0f;
            float watchedFrom = Time.time;
            while (Time.time - watchedFrom < KneelWatchSeconds)
            {
                strayed = Mathf.Max(strayed, Turned(facing, root));
                Expect(strayed <= MaxStill, $"the kneeling body turned off its work: {shown()}");
                Expect(body.Snapshot.InteractKneel && hands.TryGetLookPoint(out point), $"the look or the kneel ended early: {shown()}");
                Expect(Mathf.Abs(Bearing(root, point)) > HeadLookRules.BodyTurnBearing + LeashSlack, $"nothing to turn for: {shown()}");
                yield return null;
            }

            if (kneels)
            {
                body.SetInteractKneel(false);
            }

            yield return Wait(() => !body.Snapshot.InteractKneel && Turned(facing, root) >= RoundBearing - HeadLookRules.BodyTurnBearing - LeashSlack,
                timeoutSeconds, "the body to turn once it is up", shown);
            yield return Wait(() => !hands.TryGetLookPoint(out _), timeoutSeconds, "the second look to end", shown);
            TestSignal.Emit(nameof(HeadLookAutomation), "LookSeen", $"aside: {aside}; round: {round}; knelt {strayed:F2}° off");
        }

        /// <summary>The floor <paramref name="bearing"/> degrees to the right of where the body faces.</summary>
        private static Vector3 SpotAt(Transform root, float bearing) =>
            root.position + (Quaternion.Euler(0f, root.eulerAngles.y + bearing, 0f) * Vector3.forward * SpotDistance);

        private static float Bearing(Transform root, Vector3 point) => Vector3.SignedAngle(Flat(root.forward), Flat(point - root.position), Vector3.up);

        private static float Turned(float facing, Transform root) => Mathf.Abs(Mathf.DeltaAngle(facing, root.eulerAngles.y));

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

        private static bool IsAt(Transform root, Vector3 spot) => Flat(root.position - spot).magnitude < 0.2f;

        private static void StandAt(Entity body, Vector3 at)
        {
            at.y = body.transform.position.y;
            BodyMover.ServerTeleport(body.gameObject, at, Quaternion.identity);
        }

        private static Entity OwnBody() =>
            SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity)
                ? entity
                : throw new InvalidOperationException("HeadLookAutomation: this process has no body");

        private static Entity OtherBody()
        {
            Entity other = SubSystems.Get<EntitySubSystem>().SpawnedPlayers
                .FirstOrDefault(body => body != null && !body.IsOwner && body.Owner.IsValid);
            return other != null ? other : throw new InvalidOperationException("HeadLookAutomation: no other player's body");
        }

        private static void Expect(bool condition, string problem)
        {
            if (!condition)
            {
                throw new InvalidOperationException(problem);
            }
        }

        private static IEnumerator Wait(Func<bool> condition, float timeoutSeconds, string label, Func<string> shown = null)
        {
            float start = Time.time;
            while (!condition())
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"Timed out after {timeoutSeconds}s waiting for {label}{(shown != null ? $"; shows {shown()}" : string.Empty)}");
                }

                yield return null;
            }
        }

        /// <summary>How far the head is turned from where it rested when this was made, degrees to the right.</summary>
        private sealed class HeadTurn
        {
            private readonly Transform _root;
            private readonly Transform _head;
            private readonly Quaternion _rest;

            public HeadTurn(Transform root)
            {
                _root = root;
                _head = root.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
                _rest = Quaternion.Inverse(root.rotation) * _head.rotation;
            }

            public float Yaw => Vector3.SignedAngle(_root.forward, Flat(_head.rotation * Quaternion.Inverse(_root.rotation * _rest) * _root.forward), Vector3.up);
        }

        /// <summary>The right button and cursor of a mouse nobody holds; the real ones are off until this is disposed.</summary>
        private sealed class VirtualMouse : IDisposable
        {
            private readonly List<Mouse> _real = InputSystem.devices.OfType<Mouse>().Where(mouse => mouse.enabled).ToList();
            private readonly InputSettings.BackgroundBehavior _background = InputSystem.settings.backgroundBehavior;
            private readonly InputSettings.EditorInputBehaviorInPlayMode _editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            private readonly Mouse _mouse;
            private readonly Camera _camera;

            public VirtualMouse()
            {
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                _real.ForEach(mouse => InputSystem.DisableDevice(mouse));
                _mouse = InputSystem.AddDevice<Mouse>("HeadLookAutomationMouse");
                _mouse.MakeCurrent();
                _camera = SubSystems.Get<CameraSubSystem>().PlayerCamera.GetComponent<Camera>();
            }

            /// <summary>Holds the button with the cursor over <paramref name="spot"/> for <paramref name="seconds"/>, a frame at least.</summary>
            public IEnumerator Hold(Vector3 spot, float seconds)
            {
                // A press counts from where the cursor already is, so the cursor gets there a frame before the first one.
                if (!_mouse.rightButton.isPressed)
                {
                    InputSystem.QueueStateEvent(_mouse, new MouseState { position = _camera.WorldToScreenPoint(spot) });
                    yield return null;
                    yield return null;
                }

                float start = Time.time;
                do
                {
                    InputSystem.QueueStateEvent(_mouse, new MouseState { position = _camera.WorldToScreenPoint(spot) }.WithButton(MouseButton.Right));
                    yield return null;
                }
                while (Time.time - start < seconds);
            }

            public IEnumerator Release()
            {
                InputSystem.QueueStateEvent(_mouse, new MouseState { position = _mouse.position.ReadValue() });
                yield return null;
            }

            public void Dispose()
            {
                InputSystem.RemoveDevice(_mouse);
                _real.ForEach(mouse => InputSystem.EnableDevice(mouse));
                InputSystem.settings.backgroundBehavior = _background;
                InputSystem.settings.editorInputBehaviorInPlayMode = _editor;
            }
        }

        /// <summary>How far each reconcile and its replay turn the owner's body; a host has none.</summary>
        private sealed class TurnCorrections : IDisposable
        {
            private readonly PredictionManager _prediction = InstanceFinder.PredictionManager;
            private readonly Transform _root;
            private float _before;
            private int _count;

            public TurnCorrections(Transform root)
            {
                _root = root;
                _prediction.OnPreReconcile += HandlePreReconcile;
                _prediction.OnPostReconcile += HandlePostReconcile;
            }

            public float Worst { get; private set; }

            public override string ToString() => $"{_count} reconciles, the worst turned it {Worst:F2}°";

            public void Dispose()
            {
                _prediction.OnPreReconcile -= HandlePreReconcile;
                _prediction.OnPostReconcile -= HandlePostReconcile;
            }

            private void HandlePreReconcile(uint clientTick, uint serverTick) => _before = _root.eulerAngles.y;

            private void HandlePostReconcile(uint clientTick, uint serverTick)
            {
                _count++;
                Worst = Mathf.Max(Worst, Turned(_before, _root));
            }
        }
    }
}
