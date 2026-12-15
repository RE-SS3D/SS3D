using System;
using SS3D.Interactions;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud.Components
{
    /// <summary>
    /// Bottom-right intent, as the UI bible draws it (#gameplay/intent): one 44 px square for the intent there is, an
    /// open palm on green for Help or a fist on red for Harm, no words (owner, 2026-12-15: "one square only"). Both icons
    /// stay in the square, so a change morphs one into the other (IntentModule.uss). Tap <c>2</c> (or the square) to
    /// flip Help/Harm, with no Shift momentary override. It shows no key hints (owner, 2026-12-12).
    /// </summary>
    [UxmlElement]
    public partial class IntentModule : VisualElement
    {
        private const string HelpClass = "intent-toggle--help";
        private const string HarmClass = "intent-toggle--harm";

        public event Action ToggleRequested;

        private readonly VisualElement _toggle;
        private IntentType _intent;

        public IntentModule()
        {
            AddToClassList("intent-module");

            _toggle = new VisualElement();
            _toggle.AddToClassList("intent-toggle");
            _toggle.Add(BuildIcon("help"));
            _toggle.Add(BuildIcon("harm"));
            _toggle.RegisterCallback<ClickEvent>(_ => ToggleRequested?.Invoke());

            Add(_toggle);

            // Set before the square is on a panel, so the first look is drawn as it is, with no morph.
            _intent = IntentType.Help;
            ShowIntent(_intent);
        }

        /// <summary>Shows <paramref name="intent"/>; the HUD calls it every frame, and only a change morphs the square.</summary>
        public void SetIntent(IntentType intent)
        {
            IntentType shown = intent == IntentType.Harm ? IntentType.Harm : IntentType.Help;
            if (shown == _intent)
            {
                return;
            }

            _intent = shown;
            ShowIntent(shown);
        }

        private static VisualElement BuildIcon(string side)
        {
            VisualElement icon = new() { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("intent-toggle__icon");
            icon.AddToClassList("intent-toggle__icon--" + side);
            return icon;
        }

        private void ShowIntent(IntentType intent)
        {
            bool isHarm = intent == IntentType.Harm;
            _toggle.EnableInClassList(HelpClass, !isHarm);
            _toggle.EnableInClassList(HarmClass, isHarm);
        }
    }
}
