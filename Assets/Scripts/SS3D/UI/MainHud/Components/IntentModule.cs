using System;
using SS3D.Interactions;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud.Components
{
    /// <summary>
    /// Bottom-right Help/Harm segmented toggle, as the UI bible draws it (#gameplay/intent): an open palm and a fist, no
    /// words, the chosen side on its state's plate, which pops in when it changes. Tap <c>2</c> (or this module) to flip
    /// Help/Harm, with no Shift momentary override. It shows no key hints (owner, 2026-12-12).
    /// </summary>
    [UxmlElement]
    public partial class IntentModule : VisualElement
    {
        private const string ActiveClass = "intent-toggle__segment--active";
        private const string PopClass = "intent-toggle__segment--pop";

        /// <summary>A frame: the pop look must be drawn once before it is dropped, or the transition has nothing to ease from.</summary>
        private const long PopFrameMs = 16;

        public event Action ToggleRequested;

        private readonly VisualElement _helpSegment;
        private readonly VisualElement _harmSegment;
        private IntentType _intent;

        public IntentModule()
        {
            AddToClassList("intent-module");

            VisualElement toggle = new();
            toggle.AddToClassList("intent-toggle");

            _helpSegment = BuildSegment("help");
            _harmSegment = BuildSegment("harm");

            toggle.Add(_helpSegment);
            toggle.Add(_harmSegment);
            toggle.RegisterCallback<ClickEvent>(_ => ToggleRequested?.Invoke());

            Add(toggle);

            _intent = IntentType.Help;
            ShowIntent(_intent);
        }

        /// <summary>Shows <paramref name="intent"/>; the HUD calls it every frame, and only a change pops the chosen side.</summary>
        public void SetIntent(IntentType intent)
        {
            IntentType shown = intent == IntentType.Harm ? IntentType.Harm : IntentType.Help;
            if (shown == _intent)
            {
                return;
            }

            _intent = shown;
            ShowIntent(shown);
            Pop(shown == IntentType.Help ? _helpSegment : _harmSegment);
        }

        private static VisualElement BuildSegment(string side)
        {
            VisualElement segment = new();
            segment.AddToClassList("intent-toggle__segment");
            segment.AddToClassList("intent-toggle__segment--" + side);

            VisualElement icon = new() { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("intent-toggle__icon");
            icon.AddToClassList("intent-toggle__icon--" + side);
            segment.Add(icon);
            return segment;
        }

        private void ShowIntent(IntentType intent)
        {
            bool isHelp = intent != IntentType.Harm;
            _helpSegment.EnableInClassList(ActiveClass, isHelp);
            _harmSegment.EnableInClassList(ActiveClass, !isHelp);
        }

        /// <summary>The bible's pop: snap to the small, faded look, then let the segment's transition ease it back.</summary>
        private static void Pop(VisualElement segment)
        {
            if (segment.panel == null)
            {
                return;
            }

            segment.AddToClassList(PopClass);
            segment.schedule.Execute(() => segment.RemoveFromClassList(PopClass)).ExecuteLater(PopFrameMs);
        }
    }
}
