using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Interactions;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: furniture on a rope moves in step with the walking body as it is drawn, turns without shaking, and follows the way
    // it walked round a hairpin without standing in a wall · Not cheaper because: the network tick, the body's drawn root and real tile
    // colliders only meet on spawned, networked objects
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Drag)]
    public class DragFollowScenarios : ScenarioFixture
    {
        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        private GameObject _furniture;
        private Draggable _drag;

        [UnityTest]
        public IEnumerator Furniture_FollowsAWalk_WithoutShaking()
        {
            yield return Drag("Locker", new Vector3(0f, 0f, 0.6f), new Vector3(0f, 0f, -0.4f));
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>("DragScenarioKeyboard");
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var body = new List<float>();
            var furniture = new List<float>();
            foreach (Key key in new[] { Key.W, Key.S, Key.A, Key.D, Key.W, Key.S })
            {
                Teleport(Body, new Vector3(0f, Body.transform.position.y, -1f));
                yield return Hold(0.3f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                Vector3 bodyWas = Body.transform.position, was = _furniture.transform.position;
                for (float until = Time.time + 0.9f; Time.time < until;)
                {
                    yield return new WaitForEndOfFrame();
                    body.Add((Body.transform.position - bodyWas).magnitude / Time.deltaTime);
                    furniture.Add((_furniture.transform.position - was).magnitude / Time.deltaTime);
                    bodyWas = Body.transform.position;
                    was = _furniture.transform.position;
                }

                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            }

            Assert.IsTrue(_drag.Dragged, "It is still dragged");
            Assert.Greater(furniture.Max(), 0.5f, "It was pulled along");
            Assert.Less(Shake(furniture), Shake(body) + 0.15f, "It moves as evenly as the body that pulls it");
        }

        [UnityTest]
        public IEnumerator LongPiece_TurnsWithoutShaking()
        {
            yield return Drag("JanitorialCart", new Vector3(1f, 0f, 1f), new Vector3(1f, 0f, -0.3f));

            // There and back along a square, its corner by the walls, where the cart shook the most.
            float turned = 0f, jumps = 0f, rateWas = 0f, yaw = _furniture.transform.eulerAngles.y;
            foreach (Vector3 stop in new[] { new Vector3(1f, 0f, -2f), new Vector3(-1.5f, 0f, -2f), new Vector3(-1.5f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(1f, 0f, -2f) })
            {
                Vector3 from = Body.transform.position, to = new(stop.x, from.y, stop.z);
                float length = Vector3.Distance(from, to);
                for (float walked = 0f; walked < length; walked += 2f * Time.deltaTime)
                {
                    Teleport(Body, Vector3.Lerp(from, to, walked / length));
                    yield return new WaitForEndOfFrame();
                    float now = _furniture.transform.eulerAngles.y;
                    float step = Mathf.DeltaAngle(yaw, now);
                    turned += Mathf.Abs(step);
                    jumps += Mathf.Abs((step / Time.deltaTime) - rateWas) * Time.deltaTime;
                    (yaw, rateWas) = (now, step / Time.deltaTime);
                }
            }

            Assert.IsTrue(_drag.Dragged, "It is still dragged");
            Assert.Greater(turned, 150f, "It came round with whoever pulled it");
            Assert.Less(jumps / turned, 0.35f, "It gathers and loses speed as it turns, it doesn't shake");
        }

        [UnityTest]
        public IEnumerator Furniture_FollowsRoundAHairpin_OutOfTheWalls([Values("Locker", "JanitorialCart")] string asset)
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
                    yield return new WaitForEndOfFrame();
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
    }
}
