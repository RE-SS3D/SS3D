using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>The Floor mode's plates (<see cref="ViewerFloorEdit"/>): the items on the left, and on the right how the one picked lies.</summary>
    internal sealed class ViewerFloorPanel : IViewerModePanel
    {
        private static readonly float[] Steps = { 90f, 45f, 15f, 5f };

        private static readonly string[] StepLabels = { "90°", "45°", "15°", "5°" };

        private static readonly (string Label, Vector3 Axis)[] Axes = { ("X", Vector3.right), ("Y", Vector3.up), ("Z", Vector3.forward) };

        private readonly ViewerFloorEdit _floor;
        private readonly ViewerWidgets _ui;
        private readonly List<Action> _refreshers;
        private readonly ViewerItemBrowser _browser;
        private readonly ViewerEulerReadout _angles = new();

        private int _step;

        internal ViewerFloorPanel(ViewerFloorEdit floor, ViewerWidgets ui)
        {
            _floor = floor;
            _ui = ui;
            _refreshers = ui.Refreshers;
            _browser = new ViewerItemBrowser(floor.Bench, floor, ui);
        }

        internal void ScrollToSelection() => _browser.ScrollToSelection();

        public void BuildBar(VisualElement top)
        {
            VisualElement bar = El(top, "ih-plate", "ih-bar");
            ViewerPanelParts.Tools(bar, _ui, _floor.Bench, () => true, _floor);
        }

        public void BuildBrowser(VisualElement middle) => _browser.Build(middle);

        public void BuildInspector(VisualElement middle)
        {
            VisualElement plate = El(middle, "ih-plate", "ih-editor");
            Label name = Txt(El(plate, "ih-title-row"), string.Empty, "ih-name");
            _refreshers.Add(() => Follow(name, _floor.PickedItem != null ? _floor.PickedItem.name : "NO ITEM"));
            ScrollView scroll = new(ScrollViewMode.Vertical);
            scroll.AddToClassList("ih-scroll");
            plate.Add(scroll);
            VisualElement body = El(scroll.contentContainer, "ih-body");
            BuildRotation(body);
            BuildUpright(body);
            _refreshers.Add(() => body.SetEnabled(_floor.PickedItem != null));
            ViewerPanelParts.Saving(plate, _ui, _floor.Bench, () => "FLOOR", () => _floor.CurrentDirty, _floor.Revert, _floor.SaveCurrent);
        }

        public void BuildDock(VisualElement dock)
        {
        }

        private void BuildRotation(VisualElement body)
        {
            Txt(body, "ROTATION ON THE FLOOR  DEG", "ih-cap", "ih-cap--field");
            VisualElement rotation = El(body, "ih-fields");
            _ui.Number(rotation, "X", "ih-num--x", () => Euler().x, v => EditAngle(0, v), "0.0");
            _ui.Number(rotation, "Y", "ih-num--y", () => Euler().y, v => EditAngle(1, v), "0.0");
            _ui.Number(rotation, "Z", "ih-num--z", () => Euler().z, v => EditAngle(2, v), "0.0");

            Txt(body, "TURN BY  (WORLD AXES, Y UP)", "ih-cap", "ih-cap--field");
            _ui.Segmented(body, StepLabels, () => _step, index => _step = index);
            VisualElement picker = El(body, "ih-parts");
            foreach ((string label, Vector3 axis) in Axes)
            {
                VisualElement row = El(picker, "ih-part-row");
                Txt(row, label, "ih-part-name");
                Btn(row, "−", () => _floor.Turn(axis, -Steps[_step]), "ih-part");
                Btn(row, "+", () => _floor.Turn(axis, Steps[_step]), "ih-part");
            }
        }

        private void BuildUpright(VisualElement body)
        {
            VisualElement row = El(body, "ih-row-head");
            Txt(row, "ITEMS LIE FLAT", "ih-cap");
            Spacer(row);
            Label upright = Btn(row, "STANDS ON PURPOSE", () => _floor.SetUpright(!_floor.Current.Upright), "ih-btn--small", "ih-btn--toggle", "ih-hue-objects");
            _refreshers.Add(() => upright.EnableInClassList("is-on", _floor.Current.Upright));
            Label note = Txt(body, string.Empty, "ih-note");
            _refreshers.Add(() =>
            {
                string problem = _floor.Problem;
                Follow(note, problem != null ? "NOT FLAT: " + problem.ToUpperInvariant() : "THE ICON FOLLOWS THIS POSE UNLESS THE ICON BAKER GAVE IT ITS OWN");
                note.EnableInClassList("ih-note--warn", problem != null);
            });
        }

        private Vector3 Euler() => _angles.Read(_floor.Current.Rotation);

        private void EditAngle(int axis, float value)
        {
            Vector3 euler = Euler();
            euler[axis] = value;
            _angles.Remember(euler);
            _floor.SetRotation(Quaternion.Euler(euler));
        }

        private static void Follow(Label label, string text)
        {
            if (label.text != text)
            {
                label.text = text;
            }
        }
    }
}
