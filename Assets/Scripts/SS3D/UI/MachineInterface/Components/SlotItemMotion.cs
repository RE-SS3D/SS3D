using DG.Tweening;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.MachineInterface.Components
{
    /// <summary>
    /// An item changing slots (owner, 2026-12-25): in the slot it leaves, a copy of its icon goes up a little and fades; in the
    /// slot it arrives in, the icon comes down into place and fades in. The slot itself has its new contents at once.
    /// </summary>
    internal sealed class SlotItemMotion
    {
        private const float Seconds = 0.14f;
        private const float TravelPx = 12f;

        private readonly VisualElement _icon;
        private readonly VisualElement _shadow;
        private Tweener _leave;
        private Tweener _arrive;

        /// <param name="icon">The slot's icon.</param>
        /// <param name="shadow">The icon's shadow, which moves with it.</param>
        public SlotItemMotion(VisualElement icon, VisualElement shadow)
        {
            _icon = icon;
            _shadow = shadow;
            Ghost = new Image { pickingMode = PickingMode.Ignore };
            Ghost.style.position = Position.Absolute;
            Ghost.style.display = DisplayStyle.None;
        }

        /// <summary>The leaving item's copy, for the slot to put in its well over the icon.</summary>
        public Image Ghost { get; }

        /// <param name="item">What was shown in the slot.</param>
        /// <param name="box">Where it was shown, in the well's padding box.</param>
        public void PlayLeave(Sprite item, Rect box)
        {
            _leave?.Kill();
            Ghost.sprite = item;
            Ghost.style.left = box.x;
            Ghost.style.top = box.y;
            Ghost.style.width = box.width;
            Ghost.style.height = box.height;
            Ghost.style.display = DisplayStyle.Flex;
            Place(Ghost, 0f);
            _leave = DOTween.To(() => 0f, t => Place(Ghost, -t), 1f, Seconds)
                .SetEase(Ease.OutQuad)
                .SetUpdate(true)
                .OnComplete(() =>
                {
                    Ghost.style.display = DisplayStyle.None;
                    Ghost.sprite = null;
                });
        }

        public void PlayArrive()
        {
            _arrive?.Kill();
            PlaceIcon(-1f);
            _arrive = DOTween.To(() => -1f, PlaceIcon, 0f, Seconds)
                .SetEase(Ease.OutQuad)
                .SetUpdate(true)
                .OnComplete(Settle);
        }

        /// <summary>The icon is in place at once, for a slot that was emptied while its item was still arriving.</summary>
        public void Settle()
        {
            _arrive?.Kill();
            _arrive = null;
            Clear(_icon);
            Clear(_shadow);
        }

        private void PlaceIcon(float offset)
        {
            Place(_icon, offset);
            Place(_shadow, offset);
        }

        /// <param name="element">The icon, its shadow or the copy.</param>
        /// <param name="offset">0 in place and solid, -1 all the way up and gone.</param>
        private static void Place(VisualElement element, float offset)
        {
            element.style.translate = new Translate(0f, offset * TravelPx);
            element.style.opacity = 1f + offset;
        }

        private static void Clear(VisualElement element)
        {
            element.style.translate = StyleKeyword.Null;
            element.style.opacity = StyleKeyword.Null;
        }
    }
}
