using SS3D.Core;
using SS3D.Systems.Inputs;
using SS3D.Systems.Tile.MapEditor.Commands;
using SS3D.Systems.Tile.SpawnPoints;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>
    /// The Patrol tab's list of beacons: each one's name and which it leads to (bots.md §3, /tg/ <c>next_patrol</c>).
    /// Sits where the room tool's panel does, and sends every change as an edit, so it undoes like any other.
    /// </summary>
    internal sealed class MapEditorPatrolPanel
    {
        private const string NoNext = "(nowhere)";
        private const string MissingSuffix = " (missing)";

        private readonly MapEditorViewModel _vm;
        private readonly Action<MapEditorCommandDto[]> _submit;
        private readonly InputTextEntryScope _textEntry = new();
        private VisualElement _panel;
        private ScrollView _rows;
        private SpawnPointRegistry _watched;
        private string _shown;

        public MapEditorPatrolPanel(MapEditorViewModel viewModel, Action<MapEditorCommandDto[]> submit)
        {
            _vm = viewModel;
            _submit = submit;
        }

        public void Build(VisualElement parent)
        {
            _panel = new VisualElement { name = "patrol-panel", pickingMode = PickingMode.Position };
            _panel.AddToClassList("map-editor-patrol-panel");
            _panel.AddToClassList("map-editor-area-form");
            _panel.style.display = DisplayStyle.None;

            Label title = new("PATROL BEACONS") { pickingMode = PickingMode.Ignore };
            title.AddToClassList("map-editor-patrol-panel__title");
            _panel.Add(title);

            _rows = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            _rows.AddToClassList("map-editor-patrol-panel__rows");
            _panel.Add(_rows);
            parent.Add(_panel);
        }

        public void Refresh()
        {
            if (_panel == null)
                return;

            bool show = _vm.CurrentSubcategory == MapEditorSubcategory.Patrol && !_vm.ShowsTemplates && _vm.CurrentTool != MapEditorTool.Room && !_vm.HideUI;
            _panel.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            Watch(show && SubSystems.TryGet(out TileSubSystem tiles) ? tiles.SpawnPoints : null);
            if (show)
                Rebuild();
            else
                _textEntry.Exit();
        }

        /// <summary>The panel sits just over the library, whatever size that is.</summary>
        public void PlaceAbove(float libraryTop)
        {
            if (_panel != null)
                _panel.style.bottom = libraryTop;
        }

        private void Watch(SpawnPointRegistry registry)
        {
            if (_watched == registry)
                return;

            if (_watched != null)
                _watched.Changed -= Rebuild;
            _watched = registry;
            if (_watched != null)
                _watched.Changed += Rebuild;
        }

        private void Rebuild()
        {
            // The editor's view went away under a subscription still held.
            if (_panel.panel == null && _shown != null)
            {
                Watch(null);
                return;
            }

            List<SpawnPointRecord> beacons = _watched == null
                ? new()
                : _watched.Records.Where(PatrolBeaconRoute.IsBeacon)
                    .OrderBy(beacon => beacon.BeaconName.Length).ThenBy(beacon => beacon.BeaconName, StringComparer.Ordinal)
                    .ToList();

            // Only a real change redraws: a redraw would take the focus from a name being typed.
            StringBuilder signature = new();
            foreach (SpawnPointRecord beacon in beacons)
                signature.Append(beacon.Position).Append(beacon.BeaconName).Append('>').Append(beacon.NextBeacon).Append(';');

            if (_shown == signature.ToString() && _rows.childCount > 0)
                return;

            _shown = signature.ToString();
            _textEntry.Exit();
            _rows.Clear();
            if (beacons.Count == 0)
            {
                _rows.Add(new Label("Place beacons from the library in walking order: bots walk them as a loop."));
                return;
            }

            foreach (SpawnPointRecord beacon in beacons)
                _rows.Add(BuildRow(beacon, beacons));
        }

        private VisualElement BuildRow(SpawnPointRecord beacon, List<SpawnPointRecord> beacons)
        {
            VisualElement row = new();
            row.AddToClassList("map-editor-patrol-row");

            TextField name = new() { value = beacon.BeaconName, isDelayed = true, maxLength = PatrolBeaconRoute.MaxNameLength };
            name.AddToClassList("map-editor-area-field");
            name.AddToClassList("map-editor-patrol-row__name");
            name.RegisterCallback<FocusInEvent>(_ => _textEntry.Enter());
            name.RegisterCallback<FocusOutEvent>(_ => _textEntry.Exit());
            name.RegisterValueChangedCallback(change => Send(beacon, change.newValue, beacon.NextBeacon));
            row.Add(name);

            row.Add(new Label("then"));

            List<string> choices = new() { NoNext };
            choices.AddRange(beacons.Where(other => other.Position != beacon.Position).Select(other => other.BeaconName));
            string current = string.IsNullOrEmpty(beacon.NextBeacon) ? NoNext
                : choices.Contains(beacon.NextBeacon) ? beacon.NextBeacon : beacon.NextBeacon + MissingSuffix;
            if (!choices.Contains(current))
                choices.Add(current);

            DropdownField next = new(choices, choices.IndexOf(current));
            next.AddToClassList("map-editor-area-field");
            next.AddToClassList("map-editor-patrol-row__next");
            next.RegisterValueChangedCallback(change =>
                Send(beacon, beacon.BeaconName, change.newValue == NoNext ? string.Empty : change.newValue));
            row.Add(next);
            return row;
        }

        private void Send(SpawnPointRecord beacon, string name, string next) =>
            _submit(new[]
            {
                new MapEditorCommandDto
                {
                    Kind = MapEditorCommandKind.SetPatrolBeacon,
                    Position = beacon.Position,
                    BeaconName = name,
                    BeaconNext = next,
                },
            });
    }
}
