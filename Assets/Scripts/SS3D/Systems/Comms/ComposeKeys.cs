using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SS3D.Systems.Comms
{
    /// <summary>The compose box's keys: the modifiers that whisper and shout, and keeping UI Toolkit off the ones it handles.</summary>
    public static class ComposeKeys
    {
        /// <summary>Takes a key away from UI Toolkit, which would move focus or type it.</summary>
        public static void Suppress(EventBase evt)
        {
            evt.StopImmediatePropagation();
            evt.PreventDefault();
            if (evt.currentTarget is VisualElement element)
            {
                element.focusController?.IgnoreEvent(evt);
            }
            else if (evt.target is VisualElement target)
            {
                target.focusController?.IgnoreEvent(evt);
            }
        }

        /// <summary>How a line is said, from the modifiers held now.</summary>
        public static SpeechMode Mode()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return SpeechMode.Speak;
            }

            // Ctrl+Enter = shout takes priority over Shift+Enter = whisper (comms.md §5).
            if (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed)
            {
                return SpeechMode.Shout;
            }

            if (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed)
            {
                return SpeechMode.Whisper;
            }

            return SpeechMode.Speak;
        }
    }
}
