using System;
using System.Collections;
using System.Linq;
using SS3D.Systems.Testing;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SS3D.Tests.Recording
{
    /// <summary>
    /// Plays the filmed body with a keyboard and mouse of its own, through the game's input, so what is filmed is what a player's
    /// keys and clicks do. The computer's own mouse and keyboard are off meanwhile (<see cref="ScenarioInputDevices"/> puts them
    /// back), so the desktop stays usable during a recording.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public sealed class ScriptedPlayer : MonoBehaviour
    {
        private Keyboard _keyboard;
        private Mouse _mouse;
        private Key[] _keys = Array.Empty<Key>();
        private bool _leftButton;
        private bool _rightButton;

        /// <summary>The world point the cursor stays on, wherever the camera is; null leaves it in the middle of the screen.</summary>
        public Func<Vector3> Aim { get; set; }

        /// <summary>The way to walk, in the world; zero stands still.</summary>
        public Vector3 Move { get; set; }

        /// <summary>Holds the Run key.</summary>
        public bool Run { get; set; }

        public IEnumerator Click()
        {
            _leftButton = true;
            yield return null;
            yield return null;
            _leftButton = false;
            yield return null;
        }

        public void HoldRightButton(bool held) => _rightButton = held;

        /// <summary>Taps <paramref name="keys"/> together.</summary>
        public IEnumerator Tap(params Key[] keys)
        {
            _keys = keys;
            yield return null;
            yield return null;
            _keys = Array.Empty<Key>();
            yield return null;
        }

        public void LetGo()
        {
            Aim = null;
            Move = Vector3.zero;
            Run = false;
            _keys = Array.Empty<Key>();
            _leftButton = _rightButton = false;
        }

        private void OnEnable()
        {
            foreach (InputDevice device in InputSystem.devices)
            {
                if (device is Mouse || device is Keyboard)
                {
                    InputSystem.DisableDevice(device);
                }
            }

            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            _keyboard = InputSystem.AddDevice<Keyboard>("RecordingScenarioKeyboard");
            _mouse = InputSystem.AddDevice<Mouse>("RecordingScenarioMouse");
        }

        private void Update()
        {
            Camera view = Camera.main;
            if (view == null || !_mouse.added)
            {
                return;
            }

            Vector2 cursor = Aim != null ? view.WorldToScreenPoint(Aim()) : new Vector2(Screen.width / 2f, Screen.height / 2f);
            InputSystem.QueueStateEvent(_mouse, new MouseState { position = cursor }
                .WithButton(MouseButton.Left, _leftButton).WithButton(MouseButton.Right, _rightButton));
            InputSystem.QueueStateEvent(_keyboard, new KeyboardState(HeldKeys()));
            _mouse.MakeCurrent();
            _keyboard.MakeCurrent();
        }

        private Key[] HeldKeys()
        {
            if (Move == Vector3.zero)
            {
                return _keys;
            }

            Key[] way = KeysFor(Move);
            return Run ? way.Append(Key.Space).ToArray() : way;
        }

        /// <summary>The one or two movement keys that go nearest <paramref name="way"/> as the camera stands now.</summary>
        private static Key[] KeysFor(Vector3 way)
        {
            float angle = Mathf.DeltaAngle(WalkLineFinder.KeyYaw(), Quaternion.LookRotation(way).eulerAngles.y);
            return ((Mathf.RoundToInt(angle / 45f) + 8) % 8) switch
            {
                0 => new[] { Key.W },
                1 => new[] { Key.W, Key.D },
                2 => new[] { Key.D },
                3 => new[] { Key.S, Key.D },
                4 => new[] { Key.S },
                5 => new[] { Key.S, Key.A },
                6 => new[] { Key.A },
                _ => new[] { Key.W, Key.A },
            };
        }
    }
}
