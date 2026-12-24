using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a push broom held in both hands keeps what it meets ahead of the body, walking and running, and a click with a
    // broom or a mop on an item lying about works on the floor there (cleaning.md §3); the walking body is seen sweeping · Not cheaper because: the push follows
    // the body's real speed, which only movement input on a live host gives, and moves physics bodies
    [Category(TestCategories.Scenarios)]
    public class PushBroomScenarios : ScenarioFixture
    {
        /// <summary>The room's open floor, as in SlipScenarios.</summary>
        private static readonly Vector3 Stand = new(-2f, 0f, -1f);

        private InteractionController Controller => Body.GetComponent<InteractionController>();

        [UnityTest]
        public IEnumerator ABroomInBothHands_KeepsThingsAhead([Values(false, true)] bool run)
        {
            ChangesRoom = true;
            HumanoidLivingController living = Body.GetComponent<HumanoidLivingController>();
            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>("BroomScenarioKeyboard");
            try
            {
                Teleport(Body, new Vector3(Stand.x, Body.transform.position.y, Stand.z));
                Vector3 path = Vector3.zero;
                yield return Press(keyboard, 0.4f, () =>
                {
                    Vector3 step = Vector3.ProjectOnPlane(living.StepVelocity, Vector3.up);
                    path = step.sqrMagnitude > path.sqrMagnitude ? step : path;
                    return false;
                });
                Assert.Greater(path.magnitude, 0.6f, "Holding W walks the body");
                path.Normalize();

                PushBroom broom = HoldItem(Items.PushBroom).GetComponent<PushBroom>();
                broom.Toggle();
                Assert.IsTrue(broom.Braced, "Both hands take the broom");
                if (living.IsRunning != run)
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.CapsLock));
                    InputSystem.Update();
                    yield return null;
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    InputSystem.Update();
                    yield return Hold(0.2f);
                }

                Assert.AreEqual(run, living.IsRunning);
                // From one wall to short of the other: what is pushed must have floor left to slide on.
                Vector3 middle = new(Stand.x, Body.transform.position.y, Stand.z);
                Teleport(Body, middle - (path * (Open(middle, -path) - 0.4f)));
                Vector3 start = Body.transform.position;
                float length = Open(start, path);
                float goal = length - PushBroomRules.Reach(run ? 4f : 1.5f) - 0.5f;
                Assert.Greater(goal, 1.5f, "The room is long enough");
                Vector3 side = Vector3.Cross(Vector3.up, path);
                List<Item> items = new()
                {
                    Lay(Items.Wrench, start + (path * 0.9f) + (side * 0.2f)),
                    Lay(Items.Wirecutters, start + (path * 1.3f) - (side * 0.2f)),
                    Lay(Items.Crowbar, start + (path * 1.7f)),
                    Lay(Items.HumanIntestineSmall, start + (path * 1.1f)),
                };
                yield return Hold(0.8f);

                float Along(Item item) => Vector3.Dot(item.transform.position - Body.transform.position, path);
                float least = float.PositiveInfinity;
                Transform shown = broom.transform.Find("Visual");
                float swung = 0f;
                yield return Press(keyboard, 6f, () =>
                {
                    swung = Mathf.Max(swung, Quaternion.Angle(shown.localRotation, Quaternion.identity));
                    least = Mathf.Min(least, items.Min(Along));
                    return Vector3.Dot(Body.transform.position - start, path) > goal;
                });
                float walked = Vector3.Dot(Body.transform.position - start, path);
                Assert.Greater(walked, goal, "The body got there");
                Assert.Greater(least, 0.3f, "Nothing falls back under the feet");
                yield return Hold(0.6f);
                Assert.Greater(items.Min(Along), 0.3f, "And all of it lies ahead when the body stops");
                Assert.Greater(swung, 5f, "The broom sweeps while the body walks");
                yield return WaitFor(() => Quaternion.Angle(shown.localRotation, Quaternion.identity) < 0.1f, "it is held still again after", 1f);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
            }
        }

        [UnityTest]
        public IEnumerator AClickOnAnItemOnTheFloor_SweepsOrMopsThere()
        {
            ChangesRoom = true;
            Teleport(Body, new Vector3(1f, Body.transform.position.y, 0f));
            yield return Hold(0.5f);
            Item pack = Lay(Items.Backpack, new Vector3(1f, Body.transform.position.y, -1f));
            yield return Hold(0.8f);
            Vector3 on = pack.GetComponentInChildren<Collider>().bounds.center;

            HoldItem(Items.Mop);
            yield return Hold(0.3f);
            Assert.AreEqual("MopFloorInteraction", Controller.ClickForTesting(pack.gameObject, on), "A mop mops there");

            PushBroom broom = HoldItem(Items.PushBroom).GetComponent<PushBroom>();
            yield return Hold(0.3f);
            Assert.IsFalse(broom.Braced, "One hand is enough");
            Assert.AreEqual("SweepInteraction", Controller.ClickForTesting(pack.gameObject, on), "A broom sweeps, and opens nothing");
            GameObject floor = Physics.RaycastAll(new Vector3(1f, 1f, 1f), Vector3.down, 2f)
                .Select(hit => hit.collider.GetComponentInParent<PlacedTileObject>()).First(placed => placed != null).gameObject;
            Assert.AreEqual("SweepInteraction", Controller.ClickForTesting(floor, new Vector3(1f, floor.transform.position.y, 1f)), "And on bare floor");

            Vector3 lay = pack.transform.position;
            Assert.IsNull(Controller.RunInteractionForTesting(pack.gameObject, on, "SweepInteraction", IntentType.Help));
            yield return WaitFor(() => lay.z - pack.transform.position.z > 0.6f, "the sweep pushes it away", 3f);
        }

        /// <summary>Metres of open floor from <paramref name="from"/> to the next wall that way.</summary>
        private static float Open(Vector3 from, Vector3 way) =>
            Physics.Raycast(from + (Vector3.up * 0.4f), way, out RaycastHit hit, 20f,
                Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Items", "Characters", "BodyParts"), QueryTriggerInteraction.Ignore) ? hit.distance : 20f;

        private static Item Lay(string id, Vector3 at) =>
            SubSystems.Get<ItemSubSystem>().SpawnItem(id, at + (Vector3.up * 0.1f), Quaternion.identity);

        private Item HoldItem(string id)
        {
            EmptyHands(Body);
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItem(id, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(Body.GetComponent<Hands>().SelectedHand.Container.AddItem(item), $"{id} goes in the hand");
            return item;
        }

        /// <summary>Holds W for <paramref name="seconds"/>, or until <paramref name="done"/>, asked each frame, says so.</summary>
        private static IEnumerator Press(Keyboard keyboard, float seconds, System.Func<bool> done)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            InputSystem.Update();
            for (float held = 0f; held < seconds && !done(); held += Time.deltaTime)
            {
                keyboard.MakeCurrent(); // Again each frame: a key pressed on the real keyboard takes over.
                yield return null;
            }

            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            InputSystem.Update();
        }
    }
}
