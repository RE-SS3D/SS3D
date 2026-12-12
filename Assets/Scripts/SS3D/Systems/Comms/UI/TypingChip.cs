using SS3D.Systems.IdAccess;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Comms.UI
{
    /// <summary>
    /// The chip over someone who is writing: a speech chip with three dots for words and the speaker's department edge, but no
    /// name (that comes with the line). An antenna leads the dots when the line goes to the radio. The dots ripple like
    /// <see cref="VoiceTypingChip"/>'s, and lie small and still once the writer pauses. Looks and the pop in and out are in
    /// LocalSpeechBubble.uss (<c>comms-subtitle--typing</c>).
    /// </summary>
    internal sealed class TypingChip
    {
        private const int DotCount = 3;

        private readonly VisualElement _root = new() { name = "typing-chip", pickingMode = PickingMode.Ignore };
        private readonly VisualElement _antenna = new() { pickingMode = PickingMode.Ignore };
        private readonly VisualElement[] _dots = new VisualElement[DotCount];
        private string _departmentClass;

        internal TypingChip()
        {
            _root.AddToClassList("comms-subtitle");
            _root.AddToClassList("comms-subtitle--typing");
            _antenna.AddToClassList("comms-subtitle__icon");
            _antenna.AddToClassList("comms-subtitle__icon--radio");
            _root.Add(_antenna);
            for (int i = 0; i < DotCount; i++)
            {
                _dots[i] = new VisualElement { pickingMode = PickingMode.Ignore };
                _dots[i].AddToClassList("comms-subtitle__dot");
                _root.Add(_dots[i]);
            }
        }

        /// <summary>Whose dots these are; null while the chip is free. Kept until the line above has come back down.</summary>
        internal LocalSpeechEmitter Speaker { get; set; }

        internal bool Active { get; set; }

        /// <summary>How far the speaker's last line has made room for the dots, 0 to 1.</summary>
        internal float Lift { get; set; }

        /// <param name="head">Where the speaker's head is on <paramref name="host"/>, in panel units from its bottom left.</param>
        internal void Show(VisualElement host, Vector2 head, TypingState state, Department department)
        {
            // A chip added this frame shows from the next one: only a chip that was laid out hidden can pop in. Under the lines.
            bool ready = _root.parent == host;
            if (!ready)
            {
                host.Insert(0, _root);
            }

            _root.style.left = head.x;
            _root.style.bottom = head.y;
            _root.EnableInClassList("comms-subtitle--typing-shown", ready);

            bool paused = state is TypingState.Paused or TypingState.RadioPaused;
            _root.EnableInClassList("comms-subtitle--paused", paused);
            _antenna.style.display = state is TypingState.RadioTyping or TypingState.RadioPaused ? DisplayStyle.Flex : DisplayStyle.None;
            SetDepartment(LocalSpeechChipText.DepartmentClass(department));

            for (int i = 0; i < DotCount; i++)
            {
                float scale = paused ? 1f : Mathf.Lerp(VoiceTypingChip.QuietScale, 1f, VoiceTypingChip.Ripple(i));
                _dots[i].style.scale = new Scale(new Vector2(scale, scale));
            }
        }

        internal void Hide() => _root.RemoveFromClassList("comms-subtitle--typing-shown");

        private void SetDepartment(string departmentClass)
        {
            if (departmentClass == _departmentClass)
            {
                return;
            }

            if (_departmentClass != null)
            {
                _root.RemoveFromClassList(_departmentClass);
            }

            if (departmentClass != null)
            {
                _root.AddToClassList(departmentClass);
            }

            _departmentClass = departmentClass;
        }
    }
}
