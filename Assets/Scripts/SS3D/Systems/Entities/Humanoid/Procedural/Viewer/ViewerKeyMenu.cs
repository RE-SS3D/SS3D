using System;
using UnityEngine;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerHoldWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The menu a right click on a key (or a speed point) opens at the pointer: the timing curve on to the next (the presets of
    /// <see cref="ActionClipEasing"/>), MERGE (several keys picked) and DELETE, acting on what <see cref="Show"/> is given. A choice
    /// or a press anywhere else closes it.
    /// </summary>
    internal sealed class ViewerKeyMenu
    {
        internal static readonly string[] Labels = { "SMOOTH", "EASE", "EASE IN", "EASE OUT", "HOLD" };

        internal static readonly ActionClipEase[] Eases =
        {
            ActionClipEase.Smooth, ActionClipEase.Ease, ActionClipEase.SpeedUp, ActionClipEase.SlowDown, ActionClipEase.Hold,
        };

        private readonly ViewerHoldSetup _setup;
        private VisualElement _plate;
        private VisualElement _menu;
        private IPanel _listening;
        private Func<ActionClipEase?> _shared;
        private Action<ActionClipEase> _setEase;
        private Action _delete;
        private Action _merge;
        private VisualElement _mergeItem;

        internal ViewerKeyMenu(ViewerHoldSetup setup)
        {
            _setup = setup;
        }

        internal bool Open => _menu != null && _menu.resolvedStyle.display != DisplayStyle.None;

        internal void Build(VisualElement plate)
        {
            _plate = plate;
            _menu = El(plate, "ih-tl__menu");
            Txt(_menu, "CURVE", "ih-cap", "ih-hue-pick");
            for (int i = 0; i < Labels.Length; i++)
            {
                ActionClipEase ease = Eases[i];
                Label item = Btn(_menu, Labels[i], () => Choose(() => _setEase?.Invoke(ease)), "ih-tl__menu-item", "ih-hue-pick");
                item.userData = ease;
            }

            _mergeItem = Btn(_menu, "MERGE", () => Choose(() => _merge?.Invoke()), "ih-tl__menu-item", "ih-hue-keys");
            Btn(_menu, "DELETE", () => Choose(() => _delete?.Invoke()), "ih-tl__menu-item", "ih-hue-strike");
            SetShown(_menu, false);
        }

        /// <summary>
        /// Opens at <paramref name="panelPoint"/> (the panel's coordinates), kept inside the timeline: its curves set by
        /// <paramref name="setEase"/>, the one <paramref name="shared"/> gives lit, DELETE by <paramref name="delete"/>, and MERGE
        /// by <paramref name="merge"/> (none: not shown).
        /// </summary>
        internal void Show(Vector2 panelPoint, Func<ActionClipEase?> shared, Action<ActionClipEase> setEase, Action delete, Action merge = null)
        {
            Listen();
            _shared = shared;
            _setEase = setEase;
            _delete = delete;
            _merge = merge;
            SetShown(_mergeItem, merge != null);
            ActionClipEase? lit = _shared?.Invoke();
            foreach (VisualElement child in _menu.Children())
            {
                child.EnableInClassList("is-on", child.userData is ActionClipEase ease && lit == ease);
            }

            Rect plate = _plate.worldBound;
            SetShown(_menu, true);
            _menu.BringToFront();
            _menu.style.left = Mathf.Clamp(panelPoint.x - plate.xMin, 0f, Mathf.Max(0f, plate.width - 96f));
            _menu.style.top = Mathf.Clamp(panelPoint.y - plate.yMin, 0f, Mathf.Max(0f, plate.height - 170f));
        }

        internal void Close() => SetShown(_menu, false);

        private void Choose(Action action)
        {
            Close();
            action();
        }

        /// <summary>A press anywhere off the menu closes it (heard on the way down, before anything else takes the press).</summary>
        private void Listen()
        {
            IPanel panel = _plate.panel;
            if (panel == null || panel == _listening)
            {
                return;
            }

            _listening = panel;
            panel.visualTree.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (Open && (evt.target is not VisualElement target || !_menu.Contains(target)))
                {
                    Close();
                }
            }, TrickleDown.TrickleDown);
        }
    }
}
