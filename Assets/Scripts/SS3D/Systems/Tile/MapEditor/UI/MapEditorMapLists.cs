using SS3D.Data.Persistence;
using SS3D.Systems.Tile.MapEditor.Persistence;
using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>
    /// The Load and Save popovers' map lists: official stations, dev maps (only with Show dev maps ticked) and the
    /// user's maps, from the official map list (<see cref="MapManifest"/>, 2026-12_map-lifecycle.md).
    /// </summary>
    public static class MapEditorMapLists
    {
        /// <summary>Show dev maps, above the Load list; <paramref name="changed"/> repaints the list.</summary>
        public static Toggle DevMapsToggle(Action changed)
        {
            Toggle toggle = new("Show dev maps")
            {
                name = "map-show-dev-maps",
                value = DevMapsPreference.Show,
                tooltip = "List maps made for testing, such as Disposal test",
            };
            toggle.AddToClassList("map-editor-dev-toggle");
            toggle.RegisterValueChangedCallback(evt =>
            {
                DevMapsPreference.Show = evt.newValue;
                changed();
            });
            return toggle;
        }

        /// <summary>One row per listed map with Load and Del, under an Official / Dev / Your maps heading.</summary>
        public static void FillLoadList(VisualElement listRoot, IReadOnlyList<MapEditorMapEntry> maps,
            Action<string> load, Action<string> delete)
        {
            listRoot.Clear();

            string section = null;
            foreach (MapEditorMapEntry map in maps)
            {
                if (!Listed(map))
                    continue;

                string heading = SectionHeading(map.Class);
                if (heading != section)
                {
                    section = heading;
                    Label head = new(heading) { pickingMode = PickingMode.Ignore };
                    head.AddToClassList("map-editor-popover-label");
                    listRoot.Add(head);
                }

                string mapName = map.Name;

                VisualElement row = new() { pickingMode = PickingMode.Position };
                row.AddToClassList("map-editor-map-row");

                Label name = new(map.DisplayLabel) { pickingMode = PickingMode.Ignore };
                name.AddToClassList("map-editor-map-name");
                name.style.flexGrow = 1f;
                name.style.flexShrink = 1f;

                // Same constructor pattern as New Map — do not use --primary (width:100%).
                Button loadButton = new(() => load(mapName)) { text = "Load" };
                loadButton.AddToClassList("map-editor-action-btn");

                Button deleteButton = new(() => delete(mapName)) { text = "Del" };
                deleteButton.AddToClassList("map-editor-action-btn");

                row.Add(name);
                row.Add(loadButton);
                row.Add(deleteButton);
                listRoot.Add(row);
            }
        }

        /// <summary>One row per listed map; the one named <paramref name="current"/> is badged Overwriting.</summary>
        public static void FillOverwriteList(VisualElement listRoot, IReadOnlyList<MapEditorMapEntry> maps, string current,
            Action<string> pick)
        {
            listRoot.Clear();

            foreach (MapEditorMapEntry map in maps)
            {
                if (!Listed(map))
                    continue;

                bool isTarget = string.Equals(map.Name, current, StringComparison.OrdinalIgnoreCase);
                Button row = new(() => pick(map.Name));
                row.AddToClassList("map-editor-map-row");
                Label name = new(map.DisplayLabel) { pickingMode = PickingMode.Ignore };
                name.AddToClassList("map-editor-map-name");
                name.EnableInClassList("map-editor-map-name--overwrite-target", isTarget);
                Label badge = new(isTarget ? "Overwriting" : "Overwrite") { pickingMode = PickingMode.Ignore };
                badge.AddToClassList("map-editor-map-badge");
                badge.EnableInClassList("map-editor-map-badge--warning", isTarget);
                row.Add(name);
                row.Add(badge);
                listRoot.Add(row);
            }
        }

        private static bool Listed(MapEditorMapEntry map) => map.Class != MapClass.Dev || DevMapsPreference.Show;

        private static string SectionHeading(MapClass mapClass) => mapClass switch
        {
            MapClass.Station => "Official",
            MapClass.Dev => "Dev",
            _ => "Your maps",
        };
    }
}
