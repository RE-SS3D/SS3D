using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Inputs;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Screens;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a gamepad's right stick turns the camera; the drag, examine, point and mouse rotation keys follow a rebind, also through the saved text
    // (HeldKey, InputSubSystem.Keybinds) · Not cheaper because: needs the context table resolved on a live body and the camera that follows it
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Controls)]
    public class ControlsScenarios : ScenarioFixture
    {
        [UnityTest]
        public IEnumerator RightStick_TurnsTheCamera()
        {
            using InputFocus focus = new();
            Gamepad gamepad = InputSystem.AddDevice<Gamepad>();
            try
            {
                Transform view = Camera.main.transform;
                float before = view.eulerAngles.y;
                Push(gamepad, 0.1f);
                yield return WaitFor(() => gamepad.rightStick.x.ReadUnprocessedValue() > 0.05f, "the stick rests off centre");
                Assert.AreEqual(0f, SubSystems.Get<InputSubSystem>().CameraStick.ReadValue<float>(), "A stick that rests off centre does not turn the view");
                Push(gamepad, 1f);
                yield return WaitFor(() => Mathf.DeltaAngle(before, view.eulerAngles.y) > 10f, "the stick to the right turns the view right");
                Push(gamepad, 0f);
                yield return Hold(1f);
                before = view.eulerAngles.y;
                Push(gamepad, -1f);
                yield return WaitFor(() => Mathf.DeltaAngle(before, view.eulerAngles.y) < -10f, "the stick to the left turns the view left");
            }
            finally
            {
                InputSystem.RemoveDevice(gamepad);
            }
        }

        [UnityTest]
        public IEnumerator HeldKeys_FollowARebind()
        {
            using InputFocus focus = new();
            InputSubSystem input = SubSystems.Get<InputSubSystem>();
            string asset = input.SaveBindingOverrides();
            string system = input.SaveSystemBindingOverrides();
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                input.ResetBindingOverrides();
                yield return Hold(keyboard, Key.RightCtrl);
                Assert.IsTrue(DragClickInput.IsModifierHeld(input), "Either Ctrl drags by default");
                yield return Hold(keyboard, Key.RightShift);
                Assert.IsTrue(SearchClickInput.IsModifierHeld(input), "Either Shift examines by default");

                Assert.IsTrue(input.Rebind(RowId(input, "Drag"), "<Keyboard>/n").Accepted);
                Assert.IsTrue(input.Rebind(RowId(input, "Examine"), "<Keyboard>/k").Accepted);
                // As after a restart: the saved text goes back on.
                input.LoadBindingOverrides(input.SaveBindingOverrides(), input.SaveSystemBindingOverrides());

                yield return Hold(keyboard, Key.LeftCtrl);
                Assert.IsFalse(DragClickInput.IsModifierHeld(input), "Ctrl no longer drags");
                yield return Hold(keyboard, Key.N);
                Assert.IsTrue(DragClickInput.IsModifierHeld(input), "N drags");
                yield return Hold(keyboard, Key.K);
                Assert.IsTrue(SearchClickInput.IsModifierHeld(input), "K examines");
                using (input.PushContext(InputContext.MachineUI))
                {
                    Assert.IsTrue(SearchClickInput.IsModifierHeld(input), "K examines beside a machine window");
                }

                using (input.PushContext(InputContext.Menu))
                {
                    Assert.IsFalse(SearchClickInput.IsModifierHeld(input), "K does nothing in a menu");
                }

                using (input.PushContext(InputContext.TextEntry))
                {
                    Assert.IsFalse(input.DragModifier.enabled, "Drag is off while typing");
                }
            }
            finally
            {
                input.LoadBindingOverrides(asset, system);
                InputSystem.RemoveDevice(keyboard);
            }
        }

        // Guards: a save from before the quick equip keys, with Emotes on U, leaves the belt key unbound instead of both on one press
        // · Not cheaper because: which rows are live together comes from the running input contexts
        [UnityTest]
        public IEnumerator ASavedKey_KeepsItsJob_WhenALaterDefaultWantsIt()
        {
            InputSubSystem input = SubSystems.Get<InputSubSystem>();
            string asset = input.SaveBindingOverrides();
            string system = input.SaveSystemBindingOverrides();
            try
            {
                input.LoadBindingOverrides(null, "{\"bindings\":[{\"action\":\"System/Emotes\",\"path\":\"<Keyboard>/u\"}]}");
                yield return null;
                Assert.AreEqual("<Keyboard>/u", input.Emotes.bindings[0].effectivePath, "the player's key stays");
                Assert.IsEmpty(input.QuickEquipBelt.bindings[0].effectivePath, "the new default gives way");
                Assert.AreEqual(InputSubSystem.QuickEquipBagKey, input.QuickEquipBag.bindings[0].effectivePath, "the others keep theirs");

                input.ResetBindingOverrides();
                Assert.AreEqual(InputSubSystem.QuickEquipBeltKey, input.QuickEquipBelt.bindings[0].effectivePath, "a reset brings it back");
            }
            finally
            {
                input.LoadBindingOverrides(asset, system);
            }
        }

        [UnityTest]
        public IEnumerator PointAndMouseRotation_FollowARebind()
        {
            using InputFocus focus = new();
            InputSubSystem input = SubSystems.Get<InputSubSystem>();
            string asset = input.SaveBindingOverrides();
            string system = input.SaveSystemBindingOverrides();
            bool alternative = AlternativeCameraControls.Enabled;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            Mouse mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                // What a player gets by default. A batchmode run loads no settings, so it would test the snapping camera.
                AlternativeCameraControls.SetEnabled(true);
                input.ResetBindingOverrides();
                Assert.IsTrue(input.Rebind(RowId(input, "Point"), "<Keyboard>/n").Accepted);
                // A key with a job of its own would swap: that job would land on the middle button this clicks.
                Assert.IsTrue(input.Rebind(RowId(input, "Mouse Rotation"), "<Keyboard>/f7").Accepted);
                Hands hands = Body.GetComponent<Hands>();
                Transform view = Camera.main.transform;
                Vector2 spot = Camera.main.WorldToScreenPoint(Body.transform.position + Body.transform.forward);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = spot });
                yield return Hold(0.5f);

                InputSystem.QueueStateEvent(mouse, new MouseState { position = spot }.WithButton(MouseButton.Middle));
                yield return Hold(0.3f);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = spot });
                yield return Hold(0.3f);
                Assert.IsTrue(float.IsPositiveInfinity(hands.SecondsSincePointClick), "The middle button no longer points");
                yield return Hold(keyboard, Key.N);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return WaitFor(() => hands.SecondsSincePointClick < 5f, "N points");

                float before = view.eulerAngles.y;
                InputSystem.QueueStateEvent(mouse, new MouseState { position = spot, delta = new Vector2(40f, 0f) });
                yield return Hold(0.5f);
                Assert.Less(Mathf.Abs(Mathf.DeltaAngle(before, view.eulerAngles.y)), 1f, "The mouse alone does not turn the view");
                yield return Hold(keyboard, Key.F7);
                // The view turns a little with each move.
                for (int move = 0; move < 120 && Turned() <= 10f; move++)
                {
                    InputSystem.QueueStateEvent(mouse, new MouseState { position = spot, delta = new Vector2(40f, 0f) });
                    yield return null;
                }

                yield return WaitFor(() => Turned() > 10f, "F7 and a mouse move turn the view");

                float Turned() => Mathf.Abs(Mathf.DeltaAngle(before, view.eulerAngles.y));
            }
            finally
            {
                AlternativeCameraControls.SetEnabled(alternative);
                input.LoadBindingOverrides(asset, system);
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(keyboard);
            }
        }

        private static void Push(Gamepad gamepad, float x) =>
            InputSystem.QueueStateEvent(gamepad, new GamepadState { rightStick = new Vector2(x, 0f) });

        private static IEnumerator Hold(Keyboard keyboard, Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return WaitFor(() => keyboard[key].isPressed, $"{key} is held");
        }

        private static string RowId(InputSubSystem input, string label) => input.BuildKeybindRows().Single(row => row.Label == label).Id;

        /// <summary>Lets simulated devices reach the game while the editor has no focus.</summary>
        private sealed class InputFocus : System.IDisposable
        {
            private readonly InputSettings.BackgroundBehavior _background = InputSystem.settings.backgroundBehavior;
            private readonly InputSettings.EditorInputBehaviorInPlayMode _editor = InputSystem.settings.editorInputBehaviorInPlayMode;

            public InputFocus()
            {
                InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                InputSystem.settings.editorInputBehaviorInPlayMode =
                    InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            }

            public void Dispose()
            {
                InputSystem.settings.backgroundBehavior = _background;
                InputSystem.settings.editorInputBehaviorInPlayMode = _editor;
            }
        }
    }
}
