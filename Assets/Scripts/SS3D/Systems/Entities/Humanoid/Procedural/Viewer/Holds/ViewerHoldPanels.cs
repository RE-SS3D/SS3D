using System;
using System.Collections.Generic;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Item holds mode's plates: the hands and the tools along the top, the items on the left (<see cref="ViewerItemBrowser"/>),
    /// the item's grip and hand pose on the right (<see cref="ViewerHoldEditorPanel"/>), and what the body does with it at the bottom.
    /// </summary>
    internal sealed class ViewerHoldPanels : IViewerModePanel
    {
        private static readonly (string Label, ViewerHands Hands)[] HandChoices =
        {
            ("RIGHT", ViewerHands.Right), ("BOTH", ViewerHands.Both), ("LEFT", ViewerHands.Left),
        };

        private readonly ViewerHoldSetup _setup;
        private readonly ViewerWidgets _ui;
        private readonly List<Action> _refreshers;
        private readonly ViewerItemBrowser _browser;
        private readonly ViewerHoldEditorPanel _editor;

        internal ViewerHoldPanels(ViewerHoldSetup setup, ViewerWidgets ui)
        {
            _setup = setup;
            _ui = ui;
            _refreshers = ui.Refreshers;
            _browser = new ViewerItemBrowser(setup.Bench, setup, ui);
            _editor = new ViewerHoldEditorPanel(setup, ui);
        }

        public void BuildBar(VisualElement top)
        {
            VisualElement bar = El(top, "ih-plate", "ih-bar");
            Group(bar, "HANDS", column =>
            {
                string[] labels = { HandChoices[0].Label, HandChoices[1].Label, HandChoices[2].Label };
                return _ui.Segmented(column, labels, () => Array.FindIndex(HandChoices, choice => choice.Hands == _setup.Hands),
                    index => _setup.Hands = HandChoices[index].Hands, new[] { "ih-seg__item--right", null, "ih-seg__item--left" });
            });
            Group(bar, "EDIT", column =>
            {
                VisualElement seg = _ui.Segmented(column, new[] { "R", "L" }, () => _setup.Target.EditsWeapon ? -1 : _setup.EditLeft ? 1 : 0, index => _setup.EditLeft = index == 1,
                    new[] { "ih-seg__item--right", "ih-seg__item--left" });
                _refreshers.Add(() => seg.EnableInClassList("is-locked", _setup.Target.HandLocked));
                return seg;
            });
            ViewerPanelParts.Tools(bar, _ui, _setup.Bench, () => _setup.Tab == ViewerHoldTab.Pose, _setup);
            Label pause = Btn(bar, "PAUSE", () => _setup.Bench.Pause.Paused = !_setup.Bench.Pause.Paused, "ih-btn--bar", "ih-btn--toggle", "ih-hue-pause");
            _refreshers.Add(() => pause.EnableInClassList("is-on", _setup.Bench.Pause.Paused));

            // What the mode does (fire, throw, swing): only there when it has something to do.
            Label action = Btn(bar, string.Empty, () => _setup.Stage.DoAction(), "ih-btn--bar", "ih-btn--primary");
            _refreshers.Add(() =>
            {
                string label = _setup.Stage.ActionLabel;
                SetShown(action, label != null);
                if (label != null && action.text != label)
                {
                    action.text = label;
                }
            });
        }

        public void BuildBrowser(VisualElement middle) => _browser.Build(middle);

        public void BuildInspector(VisualElement middle) => _editor.Build(middle);

        /// <summary>Brings the chosen item into view in the list.</summary>
        internal void ScrollToSelection() => _browser.ScrollToSelection();

        // The situation bar: the intent, the mode on top of carrying, the gun's hands, where it aims ------------------------------

        private static readonly string[] ModeNames = { "CARRY", "AIM", "THROW HIGH", "THROW LOW", "POINT" };

        private static readonly (string Label, ViewerAimMode Mode)[] AimChoices =
        {
            ("OFF", ViewerAimMode.Off), ("MOUSE", ViewerAimMode.Mouse), ("SWEEP", ViewerAimMode.Sweep), ("FIXED", ViewerAimMode.Fixed),
        };

        public void BuildDock(VisualElement dock)
        {
            VisualElement plate = El(dock, "ih-plate", "ih-scene");
            VisualElement row = El(plate, "ih-scene__row");
            Group(row, "INTENT", column => _ui.Segmented(column, new[] { "HELP", "HARM" }, () => (int)_setup.Stage.Intent,
                index => _setup.Stage.Intent = (ViewerHoldIntent)index, new[] { "ih-seg__item--help", "ih-seg__item--harm" }));

            Group(row, "MODE", column =>
            {
                VisualElement seg = _ui.Segmented(column, ModeNames, () => (int)_setup.Stage.Mode, index => _setup.Stage.SetMode((ViewerHoldMode)index),
                    new[] { "ih-hue-carry", "ih-hue-aim", "ih-hue-throw", "ih-hue-throwunder", "ih-hue-point" });
                _refreshers.Add(() =>
                {
                    for (int i = 0; i < seg.childCount; i++)
                    {
                        VisualElement item = seg[i];
                        item.EnableInClassList("is-default", i == (int)_setup.Stage.DefaultMode);
                        item.EnableInClassList("is-off", i == (int)ViewerHoldMode.Aim && !_setup.Target.IsGun);
                    }
                });
                return seg;
            });

            VisualElement wield = Group(row, "GUN HANDS", column => _ui.Segmented(column, new[] { "ONE", "TWO" }, () => (int)_setup.Stage.Wield,
                index => _setup.Stage.PickWield((ViewerHoldWield)index)));
            _refreshers.Add(() => SetShown(wield, _setup.Target.IsGun));

            Group(row, "AIM AT", column =>
            {
                string[] labels = new string[AimChoices.Length];
                for (int i = 0; i < labels.Length; i++)
                {
                    labels[i] = AimChoices[i].Label;
                }

                return _ui.Segmented(column, labels, () => Array.FindIndex(AimChoices, choice => choice.Mode == _setup.Stage.AimAt),
                    index => _setup.Stage.AimAt = AimChoices[index].Mode, new[] { "ih-hue-aimoff", "ih-hue-mouse", "ih-hue-sweep", "ih-hue-fixed" });
            });

            Label note = Txt(plate, string.Empty, "ih-scene__note");
            _refreshers.Add(() =>
            {
                string text = _setup.Stage.GameNote ?? "UNDERLINED IS THE DEFAULT FOR THIS ITEM  ·  PICK ANOTHER TO TRY IT  ·  ENTER DOES THE ACTION";
                if (note.text != text)
                {
                    note.text = text;
                }

                note.EnableInClassList("is-warn", _setup.Stage.GameNote != null);
            });
        }
    }
}
