using DG.Tweening;
using SS3D.Systems.Npc;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MainHud.Components
{
    /// <summary>
    /// "You were bitten by a space carp": a chip in the alert stack that pulses for a moment after each bite, then fades out
    /// (npcs.md §5, main-hud.md §9). An event, not a hazard, so it isn't in <see cref="AlertStackState"/> and plays no cue.
    /// </summary>
    public sealed class BittenChip : VisualElement
    {
        public const string ElementName = "alert-bitten";

        private const float PulseSeconds = 0.4f;
        private const int Pulses = 3;
        private const float PulseLowOpacity = 0.35f;
        private const float FadeSeconds = 2f;

        private readonly VisualElement _box;
        private readonly Label _label;
        private Sequence _sequence;

        public BittenChip(Sprite icon)
        {
            name = ElementName;
            AddToClassList("alert-chip");
            AddToClassList("alert-chip--critical");
            AddToClassList("alert-chip--wide-label");
            style.display = DisplayStyle.None;

            _box = new VisualElement();
            _box.AddToClassList("alert-chip__box");
            VisualElement glyph = new() { pickingMode = PickingMode.Ignore };
            glyph.AddToClassList("alert-chip__glyph");
            if (icon != null)
            {
                glyph.style.backgroundImage = new StyleBackground(icon);
            }

            _box.Add(glyph);

            _label = new Label { pickingMode = PickingMode.Ignore };
            _label.AddToClassList("alert-chip__label");
            _label.AddToClassList("font-arcade");

            Add(_box);
            Add(_label);

            RegisterCallback<PointerEnterEvent>(_ => AddToClassList("alert-chip--hovered"));
            RegisterCallback<PointerLeaveEvent>(_ => RemoveFromClassList("alert-chip--hovered"));
            RegisterCallback<AttachToPanelEvent>(_ => NpcActor.LocalPlayerBitten += Show);
            RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                NpcActor.LocalPlayerBitten -= Show;
                Hide();
            });
        }

        /// <summary>Pulses and fades; another bite meanwhile starts it over.</summary>
        private void Show(string biter)
        {
            _sequence?.Kill();
            _label.text = $"You were bitten by a {biter}";
            _box.style.opacity = 1f;
            style.opacity = 1f;
            style.display = DisplayStyle.Flex;

            _sequence = DOTween.Sequence().SetUpdate(true)
                .Append(DOTween.To(() => 1f, value => _box.style.opacity = value, PulseLowOpacity, PulseSeconds)
                    .SetLoops(Pulses * 2, LoopType.Yoyo).SetEase(Ease.InOutSine))
                .Append(DOTween.To(() => 1f, value => style.opacity = value, 0f, FadeSeconds))
                .OnComplete(Hide);
        }

        private void Hide()
        {
            _sequence?.Kill();
            _sequence = null;
            RemoveFromClassList("alert-chip--hovered");
            style.display = DisplayStyle.None;
        }
    }
}
