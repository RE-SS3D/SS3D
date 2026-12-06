using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>The two-guns setting of the item shown: mirrored or a pose for each hand, and where the hands sit.</summary>
    internal sealed partial class ViewerHoldView
    {
        private static readonly string[] DualKinds = { "MIRRORED", "CUSTOM" };

        private void BuildDual(VisualElement plate)
        {
            VisualElement dual = El(plate, "ih-dual");
            VisualElement head = El(dual, "ih-row-head");
            Txt(head, "TWO GUNS", "ih-cap");
            Spacer(head);
            Segmented(head, DualKinds, () => _setup.DualCustom ? 1 : 0, index => _setup.SetDualCustom(index == 1), null, "ih-seg--small");
            Label note = Txt(dual, string.Empty, "ih-note");
            Txt(dual, "HAND SPREAD  MM  ·  SIDE  DROP  REACH", "ih-cap", "ih-cap--field");
            VisualElement fields = El(dual, "ih-fields");
            Number(fields, "S", "ih-num--x", () => _setup.DualOffset.x * 1000f, v => SetDualOffset(0, v), "0");
            Number(fields, "D", "ih-num--y", () => _setup.DualOffset.y * 1000f, v => SetDualOffset(1, v), "0");
            Number(fields, "R", "ih-num--z", () => _setup.DualOffset.z * 1000f, v => SetDualOffset(2, v), "0");
            VisualElement buttons = El(dual, "ih-own__buttons");
            Label seed = Btn(buttons, "FROM ONE-HANDED", () => _setup.StartDualFromOneHanded(), "ih-btn--small");
            _refreshers.Add(() =>
            {
                SetShown(dual, _setup.CanSetDual);
                bool custom = _setup.DualCustom;
                string text = custom
                    ? "EACH HAND HAS ITS OWN POSE (HAND POSE TAB, BOTH HANDS SHOWN); A HAND WITH NONE KEEPS THE ONE-HANDED AIM'S"
                    : "THE SECOND GUN IS HELD AS THE FIRST, MIRRORED. CUSTOM GIVES EACH HAND ITS OWN POSE";
                if (_setup.Hands != ViewerHands.Both)
                {
                    text += "  ·  SHOW BOTH HANDS TO SEE TWO GUNS";
                }

                if (note.text != text)
                {
                    note.text = text;
                }

                SetShown(buttons, custom);
            });
        }

        private void SetDualOffset(int axis, float millimetres)
        {
            Vector3 offset = _setup.DualOffset;
            offset[axis] = millimetres / 1000f;
            _setup.SetDualOffset(offset);
        }
    }
}
