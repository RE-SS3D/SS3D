using System.Collections.Generic;
using UnityEngine.InputSystem;

namespace SS3D.Tests
{
    /// <summary>
    /// Puts the Input System back the way a scenario found it. Scenarios that drive a pointer add a fake mouse, switch
    /// the real ones off and loosen the focus settings; when their own set-up failed before its <c>finally</c>, none of
    /// that came back. Devices outlive Play Mode in the editor (domain reload is off), so leaked fakes piled up run after
    /// run, the real mouse stayed off, and the owner's next Play read the cursor from a fake: no camera turn, zoom or
    /// examine (2026-12-13).
    /// </summary>
    internal sealed class ScenarioInputDevices
    {
        // Every named test device so far ends its name this way (MapEditorLockerScenarioMouse, SlipScenarioKeyboard…).
        private const string TestDeviceMarker = "Scenario";

        private readonly HashSet<InputDevice> _present = new();
        private readonly List<InputDevice> _enabled = new();
        private InputSettings.EditorInputBehaviorInPlayMode _editorBehaviour;
        private InputSettings.BackgroundBehavior _background;
        private bool _taken;

        /// <summary>Clears what an older run leaked, then remembers the devices and focus settings now.</summary>
        public void Take()
        {
            RemoveLeakedTestDevices();
            _present.Clear();
            _enabled.Clear();
            foreach (InputDevice device in InputSystem.devices)
            {
                _present.Add(device);
                if (device.enabled)
                    _enabled.Add(device);
            }

            _editorBehaviour = InputSystem.settings.editorInputBehaviorInPlayMode;
            _background = InputSystem.settings.backgroundBehavior;
            _taken = true;
        }

        /// <summary>Removes devices added since <see cref="Take"/>, switches the ones it found on back on, and restores the settings.</summary>
        public void Restore()
        {
            if (!_taken)
                return;

            _taken = false;
            var added = new List<InputDevice>();
            foreach (InputDevice device in InputSystem.devices)
            {
                if (!_present.Contains(device))
                    added.Add(device);
            }

            added.ForEach(InputSystem.RemoveDevice);
            foreach (InputDevice device in _enabled)
            {
                if (device.added && !device.enabled)
                    InputSystem.EnableDevice(device);
            }

            if (InputSystem.settings.editorInputBehaviorInPlayMode != _editorBehaviour)
                InputSystem.settings.editorInputBehaviorInPlayMode = _editorBehaviour;
            if (InputSystem.settings.backgroundBehavior != _background)
                InputSystem.settings.backgroundBehavior = _background;
        }

        private static void RemoveLeakedTestDevices()
        {
            var leaked = new List<InputDevice>();
            foreach (InputDevice device in InputSystem.devices)
            {
                if (device.name.Contains(TestDeviceMarker))
                    leaked.Add(device);
            }

            if (leaked.Count == 0)
                return;

            leaked.ForEach(InputSystem.RemoveDevice);
            // A leaked set-up switched the real pointers off; with the fakes gone they are the only ones left.
            foreach (InputDevice device in InputSystem.devices)
            {
                if (!device.enabled && (device is Mouse || device is Keyboard))
                    InputSystem.EnableDevice(device);
            }
        }
    }
}
