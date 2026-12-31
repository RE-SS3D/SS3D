using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Furniture;
using SS3D.Systems.Interactions;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: furniture on a rope moves in step with the walking body as it is drawn, turns without shaking, and follows the way
    // it walked round a hairpin and through a door without standing in a wall · Not cheaper because: the network tick, the body's drawn root and real tile
    // colliders only meet on spawned, networked objects
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Drag)]
    public class DragFollowScenarios : ScenarioFixture
    {
        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        private GameObject _furniture;
        private Draggable _drag;
        private Drawn _drawn;

        [UnityTest]
        public IEnumerator Furniture_FollowsAWalk_WithoutShaking()
        {
            yield return Drag("Locker", new Vector3(0f, 0f, 0.6f), new Vector3(0f, 0f, -0.4f));
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>("DragScenarioKeyboard");
            var body = new List<float>();
            var furniture = new List<float>();
            yield return WalkAbout(keyboard, body, furniture);

            Assert.IsTrue(_drag.Dragged, "It is still dragged");
            Assert.Greater(body.Max(), 0.5f, "The body walked");
            Assert.Greater(furniture.Max(), 0.5f, "It was pulled along");
            Assert.Less(Shake(furniture), Shake(body) + 0.15f, "It moves as evenly as the body that pulls it");
        }

        private IEnumerator WalkAbout(Keyboard keyboard, List<float> body, List<float> furniture)
        {
            foreach (Key key in new[] { Key.W, Key.S, Key.A, Key.D, Key.W, Key.S })
            {
                Teleport(Body, new Vector3(0f, Body.transform.position.y, -1f));
                yield return Hold(0.3f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                InputSystem.Update();
                for (float until = Time.time + 0.9f; Time.time < until;)
                {
                    keyboard.MakeCurrent(); // Again each frame: a key pressed on the real keyboard takes over.
                    yield return null;
                    body.Add(_drawn.BodySpeed);
                    furniture.Add(_drawn.Speed);
                }

                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.Update();
            }
        }

        [UnityTest]
        public IEnumerator LongPiece_TurnsWithoutShaking()
        {
            yield return Drag("JanitorialCart", new Vector3(1f, 0f, 1f), new Vector3(1f, 0f, -0.3f));

            // There and back along a square, its corner by the walls, where the cart shook the most.
            float turned = 0f, jumps = 0f, rateWas = 0f;
            foreach (Vector3 stop in new[] { new Vector3(1f, 0f, -2f), new Vector3(-1.5f, 0f, -2f), new Vector3(-1.5f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(1f, 0f, -2f) })
            {
                Vector3 from = Body.transform.position, to = new(stop.x, from.y, stop.z);
                float length = Vector3.Distance(from, to);
                for (float walked = 0f; walked < length; walked += 2f * Time.deltaTime)
                {
                    Teleport(Body, Vector3.Lerp(from, to, walked / length));
                    yield return null;
                    turned += Mathf.Abs(_drawn.TurnRate) * _drawn.Seconds;
                    jumps += Mathf.Abs(_drawn.TurnRate - rateWas) * _drawn.Seconds;
                    rateWas = _drawn.TurnRate;
                }
            }

            Assert.IsTrue(_drag.Dragged, "It is still dragged");
            Assert.Greater(turned, 150f, "It came round with whoever pulled it");
            Assert.Less(jumps / turned, 0.35f, "It gathers and loses speed as it turns, it doesn't shake");
        }

        [UnityTest]
        public IEnumerator Furniture_FollowsRoundAHairpin_OutOfTheWalls([Values("Locker", "SupplyCrate", "JanitorialCart")] string asset)
        {
            // On the right of the room; a table and a cart stand on the left.
            foreach (int z in new[] { 1, 0, -1 })
                Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject((TileObjectSo)Tiles.GetAsset("SteelWall"), new Vector3(1f, 0f, z), Direction.North, true,
                    true, false, out _), "A wall to walk round");
            yield return Drag(asset, new Vector3(2f, 0f, 0.5f), new Vector3(2f, 0f, -0.9f));

            float secondsInWalls = 0f;
            foreach (Vector3 stop in new[] { new Vector3(1.9f, 0f, -1.85f), new Vector3(0.15f, 0f, -1.85f), new Vector3(0.15f, 0f, 1f) })
            {
                Vector3 from = Body.transform.position, to = new(stop.x, from.y, stop.z);
                float length = Vector3.Distance(from, to);
                for (float walked = 0f; walked < length; walked += 1.6f * Time.deltaTime)
                {
                    Teleport(Body, Vector3.Lerp(from, to, walked / length));
                    yield return null;
                    if (DepthInWalls() > 0.03f)
                        secondsInWalls += Time.deltaTime;
                }
            }

            yield return Hold(0.5f);
            Assert.IsTrue(_drag.Dragged, "Nothing held it back");
            Assert.Less(_furniture.transform.position.x, 0.5f, "It came round to the other side");
            Assert.Greater(_furniture.transform.position.z, -1.4f, "and up behind the dragger");
            // The cart is nearly two tiles long: now and then an end grazes a corner on the way round.
            Assert.LessOrEqual(secondsInWalls, asset == "JanitorialCart" ? 0.3f : 0f, "It keeps out of the walls");
        }

        // A supply crate is 0.98 m wide and an open door leaves 0.8 m: it stuck there (owner hand test 2026-12-30).
        [UnityTest]
        public IEnumerator BigPiece_GoesThroughADoor([Values("SupplyCrate", "LockerFreezer")] string asset, [Values(0f, 0.3f)] float aside)
        {
            AirLockOpener door = Object.FindFirstObjectByType<AirLockOpener>();
            yield return WaitFor(() => door.IsPowered, "the door's APC powers it");
            Assert.IsTrue(door.ServerDebugHoldOpen(), "The door opens");
            Vector3 doorway = door.transform.position;
            Vector3 east = Vector3.right * Mathf.Sign(ScenarioAtmos.SideRoom.center.x - doorway.x);
            yield return Drag(asset, doorway - (east * 1.5f), doorway - (east * 0.5f));
            yield return WaitFor(() => !door.PanelsInMotion, "it stands open", 5f);

            foreach (Vector3 stop in new[] { doorway + (Vector3.forward * aside) - (east * 0.4f), doorway + (east * 0.7f), doorway + (east * 2f) })
            {
                Vector3 from = Body.transform.position, to = new(stop.x, from.y, stop.z);
                float length = Vector3.Distance(from, to);
                for (float walked = 0f; walked < length; walked += 1.6f * Time.deltaTime)
                {
                    Teleport(Body, Vector3.Lerp(from, to, walked / length));
                    yield return null;
                }
            }

            yield return Hold(0.6f);
            Assert.IsTrue(_drag.Dragged, "Nothing held it back");
            Assert.Greater(Vector3.Dot(_furniture.transform.position - doorway, east), 0.8f, "It came through the door");
            Assert.LessOrEqual(DepthInWalls(), 0.03f, "and stands clear of it");
        }

        /// <summary>How much the speed jumps from frame to frame while it moves, as a share of the speed.</summary>
        private static float Shake(List<float> speeds)
        {
            float jumps = 0f, total = 0f;
            for (int i = 1; i < speeds.Count; i++)
            {
                if (speeds[i] + speeds[i - 1] >= 0.6f)
                {
                    jumps += Mathf.Abs(speeds[i] - speeds[i - 1]);
                    total += speeds[i];
                }
            }

            return total > 0f ? jumps / total : 0f;
        }

        private IEnumerator Drag(string asset, Vector3 at, Vector3 body)
        {
            ChangesRoom = true;
            EmptyHands(Body);
            Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject((TileObjectSo)Tiles.GetAsset(asset), at, Direction.North, true, false, false, out _furniture),
                $"{asset} places in the room");
            _drag = _furniture.GetComponent<Draggable>();
            Teleport(Body, new Vector3(body.x, Body.transform.position.y, body.z));
            Vector3 look = _furniture.transform.position - Body.transform.position;
            Body.transform.rotation = Quaternion.LookRotation(new Vector3(look.x, 0f, look.z));
            yield return Hold(0.4f);
            Assert.IsNull(Body.GetComponent<InteractionController>().RunInteractionForTesting(_furniture, _furniture.transform.position, "DragInteraction",
                IntentType.Help), "An empty hand drags it");
            yield return WaitFor(() => _drag.Dragged, "the drag starts");
            _drawn = _furniture.AddComponent<Drawn>();
            _drawn.Body = Body.transform;
            yield return null;
            yield return null;
        }

        private float DepthInWalls()
        {
            Physics.SyncTransforms();
            float deepest = 0f;
            foreach (BoxCollider box in _furniture.GetComponentsInChildren<BoxCollider>().Where(box => box.enabled && !box.isTrigger))
            {
                foreach (Collider other in Physics.OverlapBox(box.bounds.center, box.bounds.extents, Quaternion.identity,
                    LayerMask.GetMask("Default", "Walls"), QueryTriggerInteraction.Ignore))
                {
                    if (!other.transform.IsChildOf(_furniture.transform)
                        && Physics.ComputePenetration(box, box.transform.position, box.transform.rotation, other, other.transform.position,
                            other.transform.rotation, out Vector3 way, out float deep) && Mathf.Abs(way.y) < 0.5f)
                        deepest = Mathf.Max(deepest, deep);
                }
            }

            return deepest;
        }

        /// <summary>
        /// How the body and the furniture moved in the last frame as drawn: both are put in place by LateUpdate, and batch mode
        /// never reaches WaitForEndOfFrame, so a scenario that waits for it hangs there.
        /// </summary>
        [DefaultExecutionOrder(10000)]
        private sealed class Drawn : MonoBehaviour
        {
            private Vector3 _bodyWas;
            private Vector3 _was;
            private float _yawWas;

            public Transform Body { get; set; }

            public float BodySpeed { get; private set; }

            public float Speed { get; private set; }

            public float TurnRate { get; private set; }

            public float Seconds { get; private set; }

            private void LateUpdate()
            {
                Seconds = Time.deltaTime;
                BodySpeed = (Body.position - _bodyWas).magnitude / Seconds;
                Speed = (transform.position - _was).magnitude / Seconds;
                TurnRate = Mathf.DeltaAngle(_yawWas, transform.eulerAngles.y) / Seconds;
                (_bodyWas, _was, _yawWas) = (Body.position, transform.position, transform.eulerAngles.y);
            }
        }
    }
}
