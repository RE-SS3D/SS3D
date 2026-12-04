using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.Selection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: the flashlight's switch against its pickup (rendering-lighting.md §3, Hero tier): Use (E) switches a held
    // light on and off, and a left click on one lying on the floor picks it up without switching it · Not cheaper
    // because: the held item's skipped reach check, the toggle's priority under pickup and the server's re-check only
    // meet on a live host's body, with the click resolved by the real selection pick
    [Category(TestCategories.Scenarios)]
    public class HandheldLightScenarios : ScenarioFixture
    {
        /// <summary>The room's open floor, as in ThrowScenarios.</summary>
        private static readonly Vector3 Stand = new(-2f, 0f, -1f);

        [UnityTest]
        public IEnumerator UseSwitchesAHeldLight_AndAClickOnADroppedOnePicksItUp()
        {
            EmptyHands(Body);
            Teleport(Body, new Vector3(Stand.x, Body.transform.position.y, Stand.z));
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            InteractionController interactions = Body.GetComponent<InteractionController>();
            Item flashlight = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.FlashlightBlue, Body.transform.position,
                Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(flashlight), "The flashlight goes in the active hand");
            HandheldLight handheld = flashlight.GetComponent<HandheldLight>();
            Assert.IsNotNull(handheld, "The flashlight carries a switch");
            yield return Hold(0.5f);
            Assert.IsFalse(handheld.IsOn, "A new flashlight is off");

            interactions.UseHeldItem();
            yield return WaitFor(() => handheld.IsOn, "Use switches the held flashlight on", 2f);
            yield return Hold(0.3f);
            interactions.UseHeldItem();
            yield return WaitFor(() => !handheld.IsOn, "Use switches it off again", 2f);

            Camera camera = Camera.main;
            Assert.IsNotNull(camera, "The host has a player camera");
            // Beside the body as the camera sees it, so the body never covers it.
            Vector3 beside = Body.transform.position
                + (Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized * 0.7f);
            Assert.IsTrue(Physics.Raycast(beside + Vector3.up, Vector3.down, out RaycastHit floor, 3f),
                "There is floor beside the body");
            Body.GetComponent<HumanInventory>().ClientPlaceItemInWorld(flashlight, floor.point, floor.normal);
            yield return WaitFor(() => hand.ItemInHand != flashlight, "the flashlight leaves the hand", 2f);
            // The drop's own hand action has to finish, or the click is ignored.
            yield return Hold(1.5f);
            Assert.IsFalse(handheld.IsOn, "Dropping it leaves it off");

            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Mouse cursor = InputSystem.AddDevice<Mouse>("HandheldLightScenarioMouse");
            // The click goes through the selection pick, a render pass; a batchmode editor renders no camera unless asked.
            System.IDisposable rendering = BatchModeCameraDriver.Render();
            try
            {
                SelectionSubSystem selection = SubSystems.Get<SelectionSubSystem>();
                Vector2 screen = default;
                // The pick is read back asynchronously, so hover trails the cursor by a few frames.
                yield return WaitFor(() =>
                {
                    screen = camera.WorldToScreenPoint(Middle(flashlight));
                    SendMouse(cursor, screen, false);
                    Selectable hovered = selection.GetCurrentSelectable();
                    return hovered != null && hovered.transform.IsChildOf(flashlight.transform);
                }, "the cursor hovers the dropped flashlight", 3f);

                SendMouse(cursor, screen, true);
                yield return null;
                SendMouse(cursor, screen, false);

                yield return WaitFor(() => hand.ItemInHand == flashlight, "a click picks the dropped flashlight up", 3f);
                yield return Hold(0.5f);
                Assert.IsFalse(handheld.IsOn, "The click that picks it up does not switch it");
            }
            finally
            {
                rendering.Dispose();
                InputSystem.RemoveDevice(cursor);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
            }
        }

        /// <summary>The middle of the item's visible meshes: a point the camera's pick lands on.</summary>
        private static Vector3 Middle(Item item)
        {
            Renderer[] renderers = item.GetComponentsInChildren<Renderer>()
                .Where(renderer => renderer.enabled && renderer is MeshRenderer)
                .ToArray();
            Assert.IsNotEmpty(renderers, "The dropped item is visible");
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers.Skip(1))
            {
                bounds.Encapsulate(renderer.bounds);
            }

            return bounds.center;
        }

        private static void SendMouse(Mouse device, Vector2 position, bool leftDown)
        {
            MouseState state = new() { position = position };
            InputSystem.QueueStateEvent(device, leftDown ? state.WithButton(MouseButton.Left) : state);
            InputSystem.Update();
            device.MakeCurrent();
        }
    }
}
