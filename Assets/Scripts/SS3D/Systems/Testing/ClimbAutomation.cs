using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Systems.Assembly;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Shoving;
using SS3D.Systems.Furniture;
using SS3D.Systems.Interactions;
using SS3D.Systems.Screens;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:climb (catalog U45): what a second client sees of a climb.
    /// <list type="bullet">
    /// <item><c>climb_watched</c>, the host: climbs a table, comes down, climbs again and is shoved off. <c>watch_climbs</c>, the
    /// client: the climb it draws takes as long, hangs on the edge, moves without a jump and ends standing on top; the shove
    /// floors the climber there too.</item>
    /// <item><c>climb_for_late_join</c>, the host: climbs while the client is away and stands there until it has looked.
    /// <c>assert_stands_on_table</c>, the client that comes back.</item>
    /// <item><c>place_climber key</c>, the host, and <c>climb_holding key</c>, the client: the client climbs with that move key held
    /// all along. W walks at the table: it gets up and then walks on, over the far edge. S walks away, which stops the climb.
    /// Run <c>walking_latency</c> on both sides first.</item>
    /// </list>
    /// </summary>
    public static class ClimbAutomation
    {
        private const float TableTop = 0.75f;

        /// <summary>A climb takes 2 s; a watcher's may start or end a few frames late (seconds).</summary>
        private const float ClimbSeconds = 2f;
        private const float ClimbSlack = 0.35f;

        /// <summary>The fastest the drawn hips may go in a climb or a fall: the pull up peaks at about 3 (m/s).</summary>
        private const float MaxHipsSpeed = 8f;

        /// <summary>A root step longer than this in one frame is a jump: walking covers 0.1 at 15 fps (metres).</summary>
        private const float Jump = 0.2f;

        /// <summary>How long the holding climber is watched: the climb, the recovery and the walk off the far side (seconds).</summary>
        private const float HoldingSeconds = 7f;

        private static readonly Vector3 TableCell = Vector3.zero;
        private static readonly Vector3 Beside = new(0f, 0f, -1.1f);
        private static readonly Vector3 WatchFrom = new(0.9f, 0f, -2.3f);

        public static bool Handles(string opcode) => opcode is "climb_watched" or "watch_climbs" or "climb_for_late_join"
            or "assert_stands_on_table" or "place_climber" or "climb_holding";

        public static IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "climb_watched" => ClimbWatched(timeoutSeconds),
            "watch_climbs" => WatchClimbs(timeoutSeconds),
            "climb_for_late_join" => ClimbForLateJoin(timeoutSeconds),
            "assert_stands_on_table" => AssertStandsOnTable(timeoutSeconds),
            "place_climber" => PlaceClimber(args[0], timeoutSeconds),
            "climb_holding" => ClimbHolding(args[0], timeoutSeconds),
            _ => throw new InvalidOperationException($"ClimbAutomation has no step {opcode}"),
        };

        private static IEnumerator ClimbWatched(float timeoutSeconds)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            if (!tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset(AssemblyNames.TableSteel), TableCell, Direction.North, replaceExisting: false).Success)
            {
                throw new InvalidOperationException("climb_watched: no room for the table");
            }

            BodyMover.ServerTeleport(Remote().gameObject, WatchFrom, Quaternion.LookRotation(TableCell - WatchFrom));
            yield return WaitSignal("watching", timeoutSeconds);

            HumanoidBodyStateMachine own = Own();
            yield return HostClimbs(own, timeoutSeconds);
            yield return WaitSignal("climb-seen", timeoutSeconds);

            BodyMover.ServerTeleport(own.gameObject, Beside, Quaternion.identity);
            yield return new WaitForSeconds(1f);
            Climbable table = Table();
            BeginClimb(own, table);
            yield return Wait(() => table.Phase == ClimbPhase.Climbing, timeoutSeconds, "climb_watched: the second climb");
            Entity shover = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(Beside + (Vector3.right * 1.1f), Quaternion.LookRotation(Vector3.left));
            yield return new WaitForSeconds(0.9f);
            new BodyShove(own.GetComponent<BodyDraggable>()).ServerShove(shover.transform, Vector3.left);
            yield return Wait(() => own.GetComponent<Ragdoll>().IsKnockedDown, 1f, "climb_watched: the shove to floor the climber");
            yield return WaitSignal("shove-seen", timeoutSeconds);
            InstanceFinder.ServerManager.Despawn(shover.gameObject);
            yield return Wait(() => ClimbSpace.Check(own) == ClimbRefusal.None, timeoutSeconds, "climb_watched: the climber to get up");
        }

        private static IEnumerator WatchClimbs(float timeoutSeconds)
        {
            HumanoidBodyStateMachine climber = null;
            yield return Wait(() => (climber = Remote()) != null && Table() != null, timeoutSeconds, "watch_climbs: the host's body and the table");
            Climbable table = Table();
            Animator animator = climber.GetComponent<Animator>();
            Ragdoll ragdoll = climber.GetComponent<Ragdoll>();
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            Transform hand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            Transform foot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);

            // The table and the bodies have only just arrived: let the first slow frames pass.
            yield return new WaitForSeconds(2f);
            Signal("watching");

            yield return Wait(() => table.Phase == ClimbPhase.Climbing, timeoutSeconds, "watch_climbs: the climb");
            float began = Time.time, held = 0f;
            HipsWatch watch = new(hips);
            while (table.Phase == ClimbPhase.Climbing)
            {
                Require(Time.time - began < ClimbSeconds + 2f, "the climb never ended here");
                yield return new WaitForEndOfFrame();
                watch.Frame();
                held += Mathf.Abs(hand.position.y - TableTop) < 0.15f ? Time.deltaTime : 0f;
            }

            float took = Time.time - began;
            while (table.Phase == ClimbPhase.Recovering || Time.time - began < ClimbSeconds + 2.5f)
            {
                yield return new WaitForEndOfFrame();
                watch.Frame();
            }

            float feet = climber.transform.position.y;
            Log($"a climb took {took:F2} s here, the hand on the edge for {held:F2} s, the hips at most {watch.Fastest:F1} m/s; they stand at {feet:F2} m, foot {foot.position.y:F2} m, hips {hips.position.y:F2} m");
            Require(Mathf.Abs(took - ClimbSeconds) < ClimbSlack, $"the climb took {took:F2} s here");
            Require(held > 0.8f, $"the hand held the edge for only {held:F2} s");
            Require(watch.Fastest < MaxHipsSpeed, $"the hips jumped: {watch.Fastest:F1} m/s");
            Require(Mathf.Abs(feet - TableTop) < 0.05f && foot.position.y > TableTop, $"they stand at {feet:F2} m, foot {foot.position.y:F2} m");
            TestSignal.Emit(climber, "ClimbSeen");
            Signal("climb-seen");

            yield return Wait(() => table.Phase == ClimbPhase.Climbing, timeoutSeconds, "watch_climbs: the second climb");
            watch = new HipsWatch(hips);
            began = Time.time;
            while (!ragdoll.IsKnockedDown)
            {
                Require(Time.time - began < ClimbSeconds, "the shove never floored them here");
                yield return new WaitForEndOfFrame();
                watch.Frame();
            }

            float shoved = Time.time;
            while (Time.time - shoved < 1.5f)
            {
                yield return new WaitForEndOfFrame();
                watch.Frame();
            }

            Log($"shoved {shoved - began:F2} s in: hips at most {watch.Fastest:F1} m/s, now at {hips.position.y:F2} m; phase {table.Phase}");
            Require(table.Phase == ClimbPhase.None && !ClimbRegistry.TryGetTopOf(climber.gameObject, out _), "the climb goes on here after the shove");
            Require(hips.position.y < 0.5f, $"their hips are still {hips.position.y:F2} m up");
            Require(watch.Fastest < MaxHipsSpeed, $"the hips jumped as they fell: {watch.Fastest:F1} m/s");
            TestSignal.Emit(climber, "ClimbShoveSeen");
            Signal("shove-seen");
        }

        private static IEnumerator ClimbForLateJoin(float timeoutSeconds)
        {
            yield return Wait(() => RemoteClients() == 0, timeoutSeconds, "climb_for_late_join: the client to leave");
            yield return HostClimbs(Own(), timeoutSeconds);
            if (RemoteClients() != 0)
            {
                throw new InvalidOperationException("climb_for_late_join: the client came back too soon; lengthen its wait before reconnect");
            }

            yield return WaitSignal("stand-seen", timeoutSeconds);
            BodyMover.ServerTeleport(Own().gameObject, WatchFrom + Vector3.left, Quaternion.identity);
        }

        private static IEnumerator AssertStandsOnTable(float timeoutSeconds)
        {
            HumanoidBodyStateMachine climber = null;
            yield return Wait(() => (climber = Remote()) != null, timeoutSeconds, "assert_stands_on_table: the host's body");
            yield return new WaitForSeconds(1.5f);
            Transform foot = climber.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.LeftFoot);
            float lowest = float.MaxValue, highest = 0f;
            for (float until = Time.time + 1f; Time.time < until;)
            {
                yield return new WaitForEndOfFrame();
                lowest = Mathf.Min(lowest, foot.position.y);
                highest = Mathf.Max(highest, foot.position.y);
            }

            Log($"after joining they stand at {climber.transform.position}, foot {lowest:F2} to {highest:F2} m up");
            Require(Mathf.Abs(climber.transform.position.y - TableTop) < 0.05f, $"they stand at {climber.transform.position}");
            Require(lowest > TableTop && highest < TableTop + 0.25f, $"their foot is {lowest:F2} to {highest:F2} m up");
            TestSignal.Emit(climber, "LateJoinClimberSeen");
            Signal("stand-seen");
        }

        private static IEnumerator PlaceClimber(string key, float timeoutSeconds)
        {
            HumanoidBodyStateMachine climber = null;
            yield return WaitSignal($"ready-{key}", timeoutSeconds);
            yield return Wait(() => (climber = Remote()) != null, timeoutSeconds, "place_climber: the client's body");
            Climbable table = Table();
            BodyMover.ServerTeleport(climber.gameObject, Beside, Quaternion.identity);
            bool began = false, up = false;
            yield return Wait(() =>
            {
                began |= table.Phase == ClimbPhase.Climbing;
                up |= table.Phase == ClimbPhase.Recovering;
                return File.Exists(PathOf($"held-{key}"));
            }, timeoutSeconds, $"place_climber {key}: the client's climb");

            string[] seen = File.ReadAllText(PathOf($"held-{key}")).Split(',');
            Vector3 there = new(Number(seen[0]), Number(seen[1]), Number(seen[2]));
            Vector3 here = ClimbSpace.RootOf(climber.gameObject);
            Log($"holding {key}: began {began}, got up {up}; the client is at {there}, the server has it at {here}");
            Require(began && up == (key == "W"), $"holding {key}: began {began}, got up {up}");
            Require(table.Phase == ClimbPhase.None, $"holding {key}: the table is still {table.Phase}");
            Require(Vector3.Distance(here, there) < 0.05f, $"the client is at {there} but the server has it at {here}");
        }

        private static IEnumerator ClimbHolding(string key, float timeoutSeconds)
        {
            HumanoidBodyStateMachine own = Own();
            Climbable table = Table();
            Actor camera = SubSystems.Get<CameraSubSystem>().PlayerCamera;
            CameraFollow follow = camera.GetComponent<CameraFollow>();
            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            // Before the keyboard is added: one added to an editor in the background is disabled.
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            follow.enabled = false;
            try
            {
                Signal($"ready-{key}");
                yield return Wait(() => Vector3.Distance(own.transform.position, Beside) < 0.1f, timeoutSeconds, "climb_holding: the server to place the body");
                yield return new WaitForSeconds(0.7f);

                // W then walks straight at the table.
                camera.Rotation = Quaternion.Euler(camera.Rotation.eulerAngles.x, 0f, 0f);
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(key == "W" ? Key.W : Key.S));
                keyboard.MakeCurrent();
                yield return Wait(() => Vector3.Distance(own.transform.position, Beside) > 0.05f, 1f, $"the {key} key to move the body");
                BeginClimb(own, table);
                yield return HoldAndWatch(own, table, key);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return new WaitForSeconds(1f);
                Vector3 at = own.transform.position;
                Signal($"held-{key}", FormattableString.Invariant($"{at.x:F4},{at.y:F4},{at.z:F4}"));
            }
            finally
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
                follow.enabled = true;
            }
        }

        /// <summary>The body's own screen while the key is held: it is put at the edge and on top, and nothing else moves it at a jump.</summary>
        private static IEnumerator HoldAndWatch(HumanoidBodyStateMachine own, Climbable table, string key)
        {
            List<string> jumps = new();
            Vector3 last = own.transform.position;
            float start = Time.time, top = 0f;
            bool climbed = false;
            while (Time.time - start < (key == "W" ? HoldingSeconds : ClimbSeconds + 1f))
            {
                yield return new WaitForEndOfFrame();
                Vector3 at = own.transform.position;
                Vector3 step = at - last;
                last = at;
                climbed |= table.Phase == ClimbPhase.Climbing;
                top = Mathf.Max(top, at.y);
                if (new Vector2(step.x, step.z).magnitude > Jump || step.y > Jump)
                {
                    jumps.Add(FormattableString.Invariant($"{Time.time - start:F2} s {step} in {table.Phase}"));
                }
            }

            Log($"holding {key}: climbed {climbed}, highest {top:F2} m, ended at {last} in {table.Phase}; jumps: {(jumps.Count == 0 ? "none" : string.Join("; ", jumps))}");
            Require(table.Phase == ClimbPhase.None && !ClimbRegistry.TryGetTopOf(own.gameObject, out _), $"holding {key}: still {table.Phase} here");
            if (key == "W")
            {
                Require(Mathf.Abs(top - TableTop) < 0.05f, $"they got {top:F2} m up");
                Require(last.z > 0.5f && last.y < 0.1f, $"they didn't walk on over the far edge: {last}");
                Require(jumps.Count <= 2, $"more than the step to the edge and the one on top: {string.Join("; ", jumps)}");
            }
            else
            {
                Require(top < 0.1f, $"walking away, they still got {top:F2} m up");
                Require(jumps.Count <= 1, $"more than the step to the edge: {string.Join("; ", jumps)}");
            }
        }

        private static IEnumerator HostClimbs(HumanoidBodyStateMachine own, float timeoutSeconds)
        {
            BodyMover.ServerTeleport(own.gameObject, Beside, Quaternion.identity);
            yield return new WaitForSeconds(1f);
            Climbable table = Table();
            BeginClimb(own, table);
            yield return Wait(() => table.Phase == ClimbPhase.Recovering, timeoutSeconds, "the host to climb the table");
            yield return Wait(() => table.Phase == ClimbPhase.None, timeoutSeconds, "the host to get its balance");
        }

        private static void BeginClimb(HumanoidBodyStateMachine body, Climbable table)
        {
#if UNITY_EDITOR
            string refusal = body.GetComponent<InteractionController>().RunInteractionForTesting(table.gameObject,
                TableCell + (Vector3.up * TableTop), nameof(ClimbInteraction), IntentType.Help);
#else
            string refusal = "RunInteractionForTesting is editor-only";
#endif
            Require(refusal == null, refusal);
        }

        private static Climbable Table() => Physics.OverlapSphere(TableCell + (Vector3.up * (TableTop - 0.1f)), 0.2f)
            .Select(collider => collider.GetComponentInParent<Climbable>()).FirstOrDefault(table => table != null);

        private static HumanoidBodyStateMachine Own() =>
            SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity)
                ? entity.GetComponent<HumanoidBodyStateMachine>()
                : throw new InvalidOperationException("mppm:climb: this player has no body");

        /// <summary>The other player's body.</summary>
        private static HumanoidBodyStateMachine Remote() => SubSystems.Get<EntitySubSystem>().SpawnedPlayers
            .Where(player => player != null).Select(player => player.GetComponent<HumanoidBodyStateMachine>())
            .FirstOrDefault(body => body != null && body.Owner.IsValid && !body.IsOwner);

        private static int RemoteClients() => InstanceFinder.ServerManager.Clients.Values.Count(connection => !connection.IsLocalClient);

        private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);

        private static string PathOf(string signal) => Path.Combine(SS3D.Application.MultiplayerPlayModePlayer.ResultDirectory, $"climb-{signal}");

        /// <summary>Tells the other player, through the folder both editors share. Moved in whole, so nobody reads half of it.</summary>
        private static void Signal(string signal, string text = "")
        {
            File.WriteAllText(PathOf(signal) + ".part", text);
            File.Move(PathOf(signal) + ".part", PathOf(signal));
        }

        private static IEnumerator WaitSignal(string signal, float timeoutSeconds) =>
            Wait(() => File.Exists(PathOf(signal)), timeoutSeconds, $"the other player's '{signal}'");

        private static IEnumerator Wait(Func<bool> condition, float timeoutSeconds, string label)
        {
            float start = Time.time;
            while (!condition())
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"Timed out after {timeoutSeconds}s waiting for {label}");
                }

                yield return null;
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException($"mppm:climb: {message}");
            }
        }

        private static void Log(string message) => Debug.Log($"[climb] {message}");

        /// <summary>How fast the drawn hips go, frame by frame. The step to the edge as a climb begins isn't one of them.</summary>
        private sealed class HipsWatch
        {
            private const float StepToEdgeSeconds = 0.3f;

            private readonly Transform _hips;
            private readonly float _from;
            private Vector3 _last;

            public HipsWatch(Transform hips)
            {
                _hips = hips;
                _from = Time.time + StepToEdgeSeconds;
                _last = hips.position;
            }

            public float Fastest { get; private set; }

            public void Frame()
            {
                float speed = Vector3.Distance(_hips.position, _last) / Mathf.Max(Time.deltaTime, 0.02f);
                _last = _hips.position;
                Fastest = Time.time > _from ? Mathf.Max(Fastest, speed) : 0f;
            }
        }
    }
}
