#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SS3D.Data.Persistence;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Editor
{
    /// <summary>
    /// Drop a mapper's exported zip here and the official map in this checkout has their changes, on top of everything
    /// changed since they started (<see cref="MapZipTool"/>). Spots both sides changed are picked here, or go back to the
    /// mapper as a map plus a message to paste.
    /// </summary>
    public sealed class MapZipWindow : EditorWindow
    {
        private const string Mapper = "mapper";
        private const string Current = "current";

        private readonly Dictionary<string, string> _picks = new();
        private string _source;
        private string _mapId;
        private string _newName;
        private ScrollView _answer;

        [MenuItem("SS3D/Maps/Update Map From Zip")]
        public static void OpenWindow()
        {
            MapZipWindow window = GetWindow<MapZipWindow>();
            window.titleContent = new GUIContent("Update Map From Zip");
            window.minSize = new Vector2(460, 420);
        }

        /// <summary>Starts over with the file at <paramref name="path"/>, as dropping it does.</summary>
        public void Open(string path)
        {
            _source = path;
            _mapId = null;
            _newName = null;
            _picks.Clear();
            Run();
        }

        public void CreateGUI()
        {
            rootVisualElement.Clear();
            rootVisualElement.style.paddingLeft = rootVisualElement.style.paddingRight = 10;
            rootVisualElement.style.paddingTop = rootVisualElement.style.paddingBottom = 10;
            rootVisualElement.Add(DropArea());
            _answer = new ScrollView { name = "map-zip-answer" };
            _answer.style.flexGrow = 1;
            _answer.style.marginTop = 10;
            rootVisualElement.Add(_answer);
        }

        private VisualElement DropArea()
        {
            VisualElement area = new() { name = "map-zip-drop" };
            area.style.height = 90;
            area.style.flexShrink = 0;
            area.style.alignItems = Align.Center;
            area.style.justifyContent = Justify.Center;
            area.style.backgroundColor = new Color(0.5f, 0.5f, 0.5f, 0.15f);
            area.Add(Text("Drop the mapper's zip here", bold: true));
            area.Add(new Button(Browse) { text = "Choose File…" });
            area.RegisterCallback<DragUpdatedEvent>(_ => DragAndDrop.visualMode = DroppedMap() != null
                ? DragAndDropVisualMode.Copy
                : DragAndDropVisualMode.Rejected);
            area.RegisterCallback<DragPerformEvent>(_ =>
            {
                string path = DroppedMap();
                DragAndDrop.AcceptDrag();
                // Runs after the drop ends, so the file manager isn't held while the tool works.
                if (path != null)
                    EditorApplication.delayCall += () => Open(path);
            });
            return area;
        }

        private static string DroppedMap() => DragAndDrop.paths.FirstOrDefault(path =>
            Path.GetExtension(path).ToLowerInvariant() is ".zip" or ".json");

        private void Browse()
        {
            string path = EditorUtility.OpenFilePanelWithFilters("The mapper's map", "", new[] { "Exported map", "zip,json" });
            if (!string.IsNullOrEmpty(path))
                Open(path);
        }

        private void Run()
        {
            MapZipTool.Result result;
            EditorUtility.DisplayProgressBar("Update Map From Zip", Path.GetFileName(_source), 0.5f);
            try
            {
                result = MapZipTool.Run(_source, _mapId, _newName, _picks);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            Show(result);
        }

        private void Show(MapZipTool.Result result)
        {
            _answer.Clear();
            _answer.Add(new HelpBox($"{Path.GetFileName(_source)}\n{Headline(result)}", result.Status switch
            {
                MapZipTool.Status.Updated => HelpBoxMessageType.Info,
                MapZipTool.Status.Failed => HelpBoxMessageType.Error,
                _ => HelpBoxMessageType.Warning,
            }));

            if (result.Status == MapZipTool.Status.Choose)
                ShowMapChoice();
            if (result.Status == MapZipTool.Status.Spots)
                ShowSpots(result);

            foreach (string note in result.notes)
                _answer.Add(Text(note));
            if (result.details.Length == 0)
                return;

            Foldout changes = new() { text = "What the mapper changed", value = false };
            foreach (string line in result.details)
                changes.Add(Text(line));
            _answer.Add(changes);
        }

        private static string Headline(MapZipTool.Result result) => result.Status switch
        {
            MapZipTool.Status.Updated => $"{result.summary}\nUpdated. Look at the map in the game, then commit: "
                + string.Join(", ", result.files.Select(Path.GetFileName)),
            MapZipTool.Status.Spots => $"{result.summary}\nThe mapper and someone else both changed {result.spots.Length} "
                + (result.spots.Length == 1 ? "spot" : "spots") + ", so nothing is updated yet.",
            _ => result.summary,
        };

        private void ShowMapChoice()
        {
            List<MapManifestEntry> maps = MapManifest.Load().maps
                .Where(entry => entry.Class is MapClass.Station or MapClass.Dev).ToList();
            DropdownField map = new("Update", maps.Select(entry => entry.name).ToList(), 0) { name = "map-zip-map" };
            _answer.Add(Row(map, new Button(() =>
            {
                _mapId = maps[map.index].id;
                Run();
            }) { text = "Update" }));

            TextField newName = new("Or add it as") { name = "map-zip-new", value = Path.GetFileNameWithoutExtension(_source) };
            _answer.Add(Row(newName, new Button(() =>
            {
                _newName = newName.value;
                Run();
            }) { text = "Add New Map" }));
        }

        private void ShowSpots(MapZipTool.Result result)
        {
            if (result.spots.Any(spot => spot.canPick))
            {
                _answer.Add(Text("Pick a side for each spot:", bold: true));
                _answer.Add(Row(PickAll("All: Mapper's", Mapper, result), PickAll("All: Keep Current", Current, result)));
            }

            foreach (MapZipTool.Spot spot in result.spots)
                _answer.Add(SpotCard(spot));

            if (result.spots.Any(spot => spot.canPick))
                _answer.Add(new Button(Run) { name = "map-zip-apply", text = "Update With These Picks" });

            _answer.Add(Text("Or let the mapper settle it: send this message with the merged zip.", bold: true));
            _answer.Add(Row(
                new Button(() => EditorGUIUtility.systemCopyBuffer = result.message) { text = "Copy Message" },
                new Button(() => EditorUtility.RevealInFinder(result.download)) { text = "Show Merged Zip" }));
        }

        private Button PickAll(string label, string side, MapZipTool.Result result) => new(() =>
        {
            foreach (MapZipTool.Spot spot in result.spots.Where(spot => spot.canPick))
                _picks[spot.id] = side;
            Show(result);
        }) { text = label };

        private VisualElement SpotCard(MapZipTool.Spot spot)
        {
            VisualElement card = new();
            card.style.marginTop = card.style.marginBottom = 4;
            card.style.paddingLeft = card.style.paddingRight = card.style.paddingTop = card.style.paddingBottom = 6;
            card.style.backgroundColor = new Color(0.5f, 0.5f, 0.5f, 0.12f);
            card.Add(Text(spot.title, bold: true));
            foreach (string fact in spot.facts)
                card.Add(Text(fact));

            if (spot.picture.Length > 0)
            {
                Label picture = new(string.Join("\n", spot.picture)) { enableRichText = false };
                picture.style.whiteSpace = WhiteSpace.Pre;
                if (EditorGUIUtility.Load("Fonts/RobotoMono/RobotoMono-Regular.ttf") is Font mono)
                    picture.style.unityFontDefinition = FontDefinition.FromFont(mono);
                card.Add(picture);
            }

            if (!spot.canPick)
                return card;

            _picks.TryGetValue(spot.id, out string picked);
            RadioButtonGroup sides = new(null, new List<string> { "Mapper's", "Keep current" })
            {
                value = picked switch { Mapper => 0, Current => 1, _ => -1 },
            };
            sides.RegisterValueChangedCallback(change => _picks[spot.id] = change.newValue == 0 ? Mapper : Current);
            card.Add(sides);
            return card;
        }

        private static VisualElement Row(params VisualElement[] children)
        {
            VisualElement row = new();
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexWrap = Wrap.Wrap;
            foreach (VisualElement child in children)
                row.Add(child);
            return row;
        }

        private static Label Text(string text, bool bold = false)
        {
            Label label = new(text) { enableRichText = false };
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginTop = label.style.marginBottom = 2;
            if (bold)
                label.style.unityFontStyleAndWeight = FontStyle.Bold;
            return label;
        }
    }
}
#endif
