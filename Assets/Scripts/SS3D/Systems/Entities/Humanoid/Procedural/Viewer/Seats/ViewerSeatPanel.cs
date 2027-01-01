using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Objects mode's plates (<see cref="ViewerSeatEdit"/>): the seats to sit on, the pose id the one picked sits in
    /// and whether it is saved, the Roll preview's toggle, the mirror toggle, a chip per bone, and the picked bone's angles (and the hips' place).
    /// </summary>
    internal sealed class ViewerSeatPanel : IViewerModePanel
    {
        private static readonly (string Group, int First, int Count, string[] Labels)[] Groups =
        {
            ("BODY", 0, 5, new[] { "HIPS", "SPINE", "CHEST", "NECK", "HEAD" }),
            ("ARM L", 5, 4, new[] { "SHLDR", "UPPER", "FORE", "HAND" }),
            ("ARM R", 9, 4, new[] { "SHLDR", "UPPER", "FORE", "HAND" }),
            ("LEG L", 13, 4, new[] { "THIGH", "SHIN", "FOOT", "TOES" }),
            ("LEG R", 17, 4, new[] { "THIGH", "SHIN", "FOOT", "TOES" }),
        };

        private readonly ViewerWidgets _ui;
        private readonly List<Action> _refreshers;
        private readonly ViewerEulerReadout _angles = new();

        internal ViewerSeatPanel(ViewerSeatEdit seats, ViewerWidgets ui)
        {
            Seats = seats;
            _ui = ui;
            _refreshers = ui.Refreshers;
        }

        private ViewerSeatEdit Seats { get; }

        public void BuildBar(VisualElement top)
        {
            VisualElement bar = El(top, "ih-plate", "ih-bar");
            ViewerPanelParts.Tools(bar, _ui, Seats.Bench, () => Seats.SelectedBone != 0, Seats);
        }

        /// <summary>None: the seats are listed over the pose, on the right.</summary>
        public void BuildBrowser(VisualElement middle)
        {
        }

        public void BuildInspector(VisualElement middle)
        {
            VisualElement plate = El(middle, "ih-plate", "ih-editor");
            Txt(El(plate, "ih-title-row"), "OBJECTS", "ih-name");
            ScrollView scroll = new(ScrollViewMode.Vertical);
            scroll.AddToClassList("ih-scroll");
            plate.Add(scroll);
            BuildPose(El(scroll.contentContainer, "ih-body"));
            ViewerPanelParts.Saving(plate, _ui, Seats.Bench, () => "SEAT", () => Seats.CurrentDirty, Seats.Revert, () => Seats.SaveCurrent());
        }

        public void BuildDock(VisualElement dock)
        {
        }

        private void BuildPose(VisualElement body)
        {
            Txt(body, "SEAT", "ih-cap");
            VisualElement list = El(body, "ih-seat-list");
            Label empty = Txt(body, "NO SEAT PREFABS UNDER ASSETS/CONTENT", "ih-empty");
            int built = -1;
            _refreshers.Add(() =>
            {
                // The seats are found when the mode first starts.
                if (built != Seats.Seats.Count)
                {
                    built = Seats.Seats.Count;
                    list.Clear();
                    foreach (ViewerSeatEdit.Seat seat in Seats.Seats)
                    {
                        AddRow(list, seat);
                    }
                }

                SetShown(empty, Seats.Scanned && Seats.Seats.Count == 0);
            });

            BuildPoseHead(body);
            VisualElement bonesHead = El(body, "ih-row-head");
            Txt(bonesHead, "BONES", "ih-cap");
            Spacer(bonesHead);
            // On, turning an arm or leg bone turns the other side's to match, mirrored.
            Label mirror = Btn(bonesHead, "MIRROR L/R", () => Seats.Mirror = !Seats.Mirror, "ih-btn--small", "ih-btn--toggle", "ih-hue-objects");
            _refreshers.Add(() => mirror.EnableInClassList("is-on", Seats.Mirror));
            VisualElement picker = El(body, "ih-parts");
            foreach ((string group, int first, int count, string[] labels) in Groups)
            {
                VisualElement row = El(picker, "ih-part-row");
                Txt(row, group, "ih-part-name");
                for (int i = 0; i < count; i++)
                {
                    BoneChip(row, first + i, labels[i]);
                }
            }

            BuildFields(body);
        }

        private void AddRow(VisualElement list, ViewerSeatEdit.Seat seat)
        {
            VisualElement row = El(list, "ih-row");
            El(row, "ih-row__stripe", "ih-tint-bg");
            Txt(row, seat.Name, "ih-row__name");
            Txt(row, ("POSE " + seat.PoseId).ToUpperInvariant(), "ih-row__detail");
            VisualElement dirty = El(row, "ih-row__dirty");
            row.AddManipulator(new Clickable(() => Seats.Select(seat)));
            _refreshers.Add(() =>
            {
                row.EnableInClassList("is-selected", Seats.Selected == seat);
                dirty.EnableInClassList("is-on", Seats.Drafts.IsDirty(seat.PoseId));
            });
        }

        /// <summary>The pose id shown, how many seats share it, and whether the game sits in it yet.</summary>
        private void BuildPoseHead(VisualElement body)
        {
            VisualElement head = El(body, "ih-row-head");
            Label title = Txt(head, string.Empty, "ih-part-title");
            Spacer(head);
            // The Roll preview: the seat goes round a loop of starts, stops, spins and a spray's glide, the body flopping in it.
            Label roll = Btn(head, "ROLL", () => Seats.SetRolling(!Seats.Rolling), "ih-btn--small", "ih-btn--toggle", "ih-hue-objects");
            Btn(head, "START POSE", () => Seats.ResetToStart(), "ih-btn--small");
            Label note = Txt(body, string.Empty, "ih-note");
            _refreshers.Add(() =>
            {
                roll.EnableInClassList("is-on", Seats.Rolling);
                roll.SetEnabled(Seats.Selected != null);
            });
            _refreshers.Add(() =>
            {
                ViewerSeatEdit.Seat seat = Seats.Selected;
                string text = seat == null ? "NO SEAT" : ("POSE " + seat.PoseId).ToUpperInvariant();
                if (title.text != text)
                {
                    title.text = text;
                }

                string line = seat == null ? string.Empty
                    : (Seats.HasSaved ? "SAVED: THE GAME SITS IN THIS POSE" : "NOT SAVED YET: THE GAME SITS IN THE PROCEDURAL POSE")
                    + $"  ·  {Seats.SeatsUsing(seat.PoseId)} SEAT(S) SHARE IT";
                if (note.text != line)
                {
                    note.text = line;
                }

                SetShown(note, seat != null);
            });
        }

        private void BoneChip(VisualElement row, int bone, string label)
        {
            Label chip = Btn(row, label, () => Seats.SelectBone(bone), "ih-part");
            _refreshers.Add(() => chip.EnableInClassList("is-on", Seats.SelectedBone == bone));
        }

        private void BuildFields(VisualElement body)
        {
            VisualElement head = El(body, "ih-row-head");
            Label title = Txt(head, string.Empty, "ih-part-title");
            Spacer(head);
            Btn(head, "RESET BONE", () => Seats.ResetBone(), "ih-btn--small");

            Label rotationCap = Txt(body, string.Empty, "ih-cap", "ih-cap--field");
            VisualElement rotation = El(body, "ih-fields");
            _ui.Number(rotation, "X", "ih-num--x", () => Euler().x, v => EditAngle(0, v), "0.0");
            _ui.Number(rotation, "Y", "ih-num--y", () => Euler().y, v => EditAngle(1, v), "0.0");
            _ui.Number(rotation, "Z", "ih-num--z", () => Euler().z, v => EditAngle(2, v), "0.0");
            Label placeCap = Txt(body, "HIPS FROM THE SEAT'S SPOT  MM  (X RIGHT, Y UP, Z FORWARD)", "ih-cap", "ih-cap--field");
            VisualElement place = El(body, "ih-fields");
            _ui.Number(place, "X", "ih-num--x", () => Seats.HipsPosition.x * 1000f, v => EditPlace(0, v / 1000f), "0.0");
            _ui.Number(place, "Y", "ih-num--y", () => Seats.HipsPosition.y * 1000f, v => EditPlace(1, v / 1000f), "0.0");
            _ui.Number(place, "Z", "ih-num--z", () => Seats.HipsPosition.z * 1000f, v => EditPlace(2, v / 1000f), "0.0");
            _refreshers.Add(() =>
            {
                bool hips = Seats.SelectedBone == 0;
                string text = ViewerSeatEdit.Bones[Seats.SelectedBone].Replace('_', ' ').ToUpperInvariant();
                if (title.text != text)
                {
                    title.text = text;
                }

                string cap = hips ? "ROTATION  DEG  (IN THE SEAT'S AXES)" : "ROTATION  DEG  (LOCAL)";
                if (rotationCap.text != cap)
                {
                    rotationCap.text = cap;
                }

                SetShown(placeCap, hips);
                SetShown(place, hips);
                bool editable = Seats.Current != null;
                rotation.SetEnabled(editable);
                place.SetEnabled(editable);
            });
        }

        private Vector3 Euler() => Seats.TryGetRotation(out Quaternion rotation) ? _angles.Read(rotation) : Vector3.zero;

        private void EditAngle(int axis, float value)
        {
            Vector3 euler = Euler();
            euler[axis] = value;
            _angles.Remember(euler);
            Seats.SetRotation(Quaternion.Euler(euler));
        }

        private void EditPlace(int axis, float value)
        {
            Vector3 position = Seats.HipsPosition;
            position[axis] = value;
            Seats.SetHipsPosition(position);
        }
    }
}
