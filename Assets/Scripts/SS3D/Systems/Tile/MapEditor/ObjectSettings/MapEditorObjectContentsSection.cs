using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using SS3D.Systems.Inputs;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Tile.MapEditor.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.ObjectSettings
{
    /// <summary>
    /// The Settings panel's Contents section (<see cref="ObjectContents"/>). A locker type with a preset has its
    /// <b>Preset contents</b> switch on top, on by default (owner, 2027-01-01); everything below it is what the mapper adds,
    /// and the list marks the preset's own items, which only the switch takes out. The adding controls come first and stay put
    /// (owner, 2026-12-20): a search of the item palette whose matches are picked with a click, an amount and an
    /// ADD button. Below them, in a list of fixed height, each storage and what it holds, nested ones indented: − and +
    /// on a stack (Shift: ten), × to take an item out, EMPTY, and ADD to aim the adding at a bag or box inside. With the
    /// pointer on a match or a listed item, a number key 1–9 puts that many in (owner: "press 1 to put 1 and 5 to put
    /// 5"); the editor's tool hotkeys hold off meanwhile (<see cref="TakesNumberKeys"/>). Every change is one
    /// <see cref="ObjectContentsEdit"/>; the server answers with the rows as they now stand.
    /// </summary>
    public sealed class MapEditorObjectContentsSection
    {
        private const int MaxMatches = 12;
        private const int FastStep = 10;
        private const float IndentPerDepth = 12f;
        private const string SelectedClass = "map-editor-object-contents__match--on";

        private static readonly Key[] NumberKeys =
        {
            Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9,
        };

        private static readonly Key[] NumpadKeys =
        {
            Key.Numpad1, Key.Numpad2, Key.Numpad3, Key.Numpad4, Key.Numpad5, Key.Numpad6, Key.Numpad7, Key.Numpad8, Key.Numpad9,
        };

        private readonly InputTextEntryScope _textEntry;
        private readonly Func<string, int, IReadOnlyList<(string AssetName, string Label)>> _searchItems;
        private readonly Action<ObjectContentsEdit> _send;
        private readonly Func<string, Sprite> _iconOf;
        private readonly VisualElement _presets;
        private readonly Label _addTarget;
        private readonly TextField _search;
        private readonly ScrollView _matches;
        private readonly TextField _amount;
        private readonly Button _add;
        private readonly ScrollView _list;

        private ObjectContentsRow[] _rows = Array.Empty<ObjectContentsRow>();
        private string _renderedShape;
        private string _addPath;
        private string _picked;
        private string _pickedLabel;

        /// <param name="searchItems">Item assets matching a term, at most the count given: asset name and label.</param>
        /// <param name="send">Sends an edit; the panel fills in the object.</param>
        /// <param name="iconOf">An item asset's palette icon, or null.</param>
        public MapEditorObjectContentsSection(InputTextEntryScope textEntry,
            Func<string, int, IReadOnlyList<(string AssetName, string Label)>> searchItems, Action<ObjectContentsEdit> send,
            Func<string, Sprite> iconOf = null)
        {
            _textEntry = textEntry;
            _searchItems = searchItems;
            _send = send;
            _iconOf = iconOf;

            Root = new VisualElement { name = "object-contents" };
            Root.AddToClassList("map-editor-object-contents");
            Root.style.display = DisplayStyle.None;

            _presets = Element("object-contents-presets", "map-editor-object-contents__presets");
            Root.Add(_presets);

            VisualElement add = Element("object-contents-add", "map-editor-object-contents__add");
            _addTarget = new Label { name = "object-contents-add-target" };
            _addTarget.AddToClassList("map-editor-object-contents__heading");
            add.Add(_addTarget);

            _search = TextBox("object-contents-search", "map-editor-object-contents__search");
            _search.textEdition.placeholder = "Search items to add…";
            _search.RegisterValueChangedCallback(_ => RefreshMatches());
            add.Add(_search);

            _matches = new ScrollView(ScrollViewMode.Vertical) { name = "object-contents-matches" };
            _matches.AddToClassList("map-editor-object-contents__matches");
            add.Add(_matches);

            VisualElement amountRow = Element("object-contents-amount-row", "map-editor-object-contents__amount-row");
            _amount = TextBox("object-contents-amount", "map-editor-object-contents__amount");
            _amount.value = "1";
            _amount.isDelayed = true;
            _amount.RegisterValueChangedCallback(evt =>
            {
                _amount.SetValueWithoutNotify(Amount(evt.newValue).ToString(CultureInfo.InvariantCulture));
                RefreshAddButton();
            });
            amountRow.Add(_amount);
            _add = new Button(() => Add(_picked, _addPath, Amount(_amount.value))) { name = "object-contents-add-button" };
            _add.AddToClassList("map-editor-object-settings__step");
            _add.AddToClassList("map-editor-object-contents__add-button");
            amountRow.Add(_add);
            add.Add(amountRow);
            add.Add(Text("Point at an item and press 1–9 to put that many in", "map-editor-object-contents__hint"));
            Root.Add(add);

            _list = new ScrollView(ScrollViewMode.Vertical) { name = "object-contents-list" };
            _list.AddToClassList("map-editor-object-contents__list");
            Root.Add(_list);
            RefreshAddButton();
        }

        public VisualElement Root { get; }

        /// <summary>Whether the object has a storage to show.</summary>
        public bool HasRows => _rows.Length > 0;

        /// <summary>Where adding puts items: a storage path from the rows.</summary>
        public string AddPath => _addPath;

        /// <summary>The item the ADD button puts in, or null.</summary>
        public string PickedItem => _picked;

        /// <summary>
        /// The pointer is on the section and no box in it is being typed in: number keys add items here, so the editor's
        /// tool hotkeys (1–5) must not also run.
        /// </summary>
        public bool TakesNumberKeys => Root.panel != null && Root.resolvedStyle.display == DisplayStyle.Flex
            && !IsTyping() && Root.Contains(UnderPointer());

        /// <summary>Shows <paramref name="rows"/>, rebuilding the list only when something in it changed.</summary>
        public void Render(ObjectContentsRow[] rows)
        {
            _rows = rows ?? Array.Empty<ObjectContentsRow>();
            Root.style.display = _rows.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (_rows.All(row => row.AddPath != _addPath || string.IsNullOrEmpty(row.AddPath)))
                _addPath = _rows.FirstOrDefault(row => row.IsStorage).AddPath;

            string target = LabelOf(_addPath);
            _addTarget.text = target == null ? "ADD ITEMS" : "ADD ITEMS INTO " + target.ToUpperInvariant();

            string shape = Shape(_rows) + "|" + _addPath;
            if (shape == _renderedShape)
                return;

            _renderedShape = shape;
            Vector2 scroll = _list.scrollOffset;
            _list.Clear();
            _presets.Clear();
            foreach (ObjectContentsRow row in _rows)
            {
                if (row.IsStorage && row.Preset != (byte)ContainerContentsSetup.PresetUse.Unsaid)
                    _presets.Add(PresetSwitch(row));

                _list.Add(row.IsStorage ? StorageRow(row) : ItemRow(row));
            }

            // A rebuilt list keeps its place, so taking an item out doesn't jump it back to the top.
            _list.scrollOffset = scroll;
        }

        /// <summary>Every frame the panel is shown: a number key with the pointer on a match or an item puts that many in.</summary>
        public void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !TakesNumberKeys)
                return;

            for (int i = 0; i < NumberKeys.Length; i++)
            {
                if (!keyboard[NumberKeys[i]].wasPressedThisFrame && !keyboard[NumpadKeys[i]].wasPressedThisFrame)
                    continue;

                for (VisualElement element = UnderPointer(); element != null && element != Root; element = element.parent)
                {
                    if (element.userData is Action<int> put)
                    {
                        put(i + 1);
                        return;
                    }
                }

                return;
            }
        }

        /// <summary>Forgets the object: the next one starts with an empty search aimed at its first storage.</summary>
        public void Clear()
        {
            _rows = Array.Empty<ObjectContentsRow>();
            _renderedShape = null;
            _addPath = null;
            _picked = null;
            _pickedLabel = null;
            _list.Clear();
            _presets.Clear();
            _matches.Clear();
            _search.SetValueWithoutNotify(string.Empty);
            RefreshAddButton();
            Root.style.display = DisplayStyle.None;
        }

        /// <summary>Points adding at <paramref name="path"/> (a storage path from the rows).</summary>
        public void AimAddAt(string path)
        {
            _addPath = path;
            _renderedShape = null;
            Render(_rows);
            _search.Focus();
        }

        /// <summary>Picks the item the ADD button puts in.</summary>
        public void Pick(string assetName, string label)
        {
            _picked = assetName;
            _pickedLabel = label;
            foreach (VisualElement match in _matches.Children())
                match.EnableInClassList(SelectedClass, match.name == "object-contents-match-" + assetName);

            RefreshAddButton();
        }

        private VisualElement PresetSwitch(ObjectContentsRow row)
        {
            string label = _rows.Count(other => other.IsStorage && other.Depth == 0) > 1 ? $"Preset contents ({row.Label})" : "Preset contents";
            MapEditorView.SwitchRow toggle = new(label, row.Preset == (byte)ContainerContentsSetup.PresetUse.On)
            {
                name = "object-contents-" + row.Path + "-preset",
                tooltip = "What this type of locker always comes with. Off: it holds only what you add below",
            };
            toggle.ValueChanged += on => Send(row, ObjectContentsAction.SetPreset, on ? 1 : 0);
            return toggle;
        }

        private VisualElement StorageRow(ObjectContentsRow row)
        {
            VisualElement line = Line(row, "map-editor-object-contents__storage");
            line.Add(Text(row.Label, "map-editor-object-contents__storage-label"));
            line.Add(Text($"{row.Count}/{row.Max}", "map-editor-object-contents__count"));
            if (_rows.Count(other => other.IsStorage && other.Depth == 0) > 1)
                line.Add(RowButton(row, "add", "ADD", "Add items here", () => AimAddAt(row.AddPath)));

            if (_rows.Any(item => !item.IsStorage && StorageOf(item.Path) == row.Path && item.Count > item.PresetCount))
                line.Add(RowButton(row, "empty", "EMPTY", "Take out everything you added", () => Send(row, ObjectContentsAction.Empty, 0)));

            return line;
        }

        private VisualElement ItemRow(ObjectContentsRow row)
        {
            VisualElement line = Line(row, "map-editor-object-contents__item");
            line.EnableInClassList("map-editor-object-contents__item--preset", row.PresetCount > 0);
            line.Add(Icon(row.AssetName));
            line.Add(Text(row.Label, "map-editor-object-contents__item-label"));
            if (row.Max > 1)
            {
                line.Add(RowButton(row, "dec", "−", "One fewer (Shift: ten)", () => Send(row, ObjectContentsAction.SetCount, row.Count - Step())));
                line.Add(Text(row.Count.ToString(CultureInfo.InvariantCulture), "map-editor-object-contents__count"));
                line.Add(RowButton(row, "inc", "+", "One more (Shift: ten)", () => Send(row, ObjectContentsAction.SetCount, row.Count + Step())));
            }

            if (!string.IsNullOrEmpty(row.AddPath))
                line.Add(RowButton(row, "add", "ADD", "Add items into this", () => AimAddAt(row.AddPath)));

            // The preset's own only come out with the switch.
            line.Add(row.PresetCount > 0
                ? Text("PRESET", "map-editor-object-contents__preset-mark")
                : RowButton(row, "remove", "×", "Take it out", () => Send(row, ObjectContentsAction.Remove, 0)));

            // 1–9 with the pointer here puts more of the same beside it.
            string storage = StorageOf(row.Path);
            if (!string.IsNullOrEmpty(row.AssetName) && storage != null)
                line.userData = (Action<int>)(amount => Add(row.AssetName, storage, amount));

            return line;
        }

        private void RefreshMatches()
        {
            _matches.Clear();
            string term = _search.value?.Trim();
            if (string.IsNullOrEmpty(term) || _searchItems == null)
            {
                Pick(null, null);
                return;
            }

            IReadOnlyList<(string AssetName, string Label)> found = _searchItems(term, MaxMatches);
            foreach ((string assetName, string label) in found)
            {
                Button match = new(() => Pick(assetName, label))
                {
                    name = "object-contents-match-" + assetName,
                    tooltip = "Click to pick it · point at it and press 1–9 to put that many in",
                    userData = (Action<int>)(amount => Add(assetName, _addPath, amount)),
                };
                match.AddToClassList("map-editor-object-contents__match");
                match.Add(Icon(assetName));
                Label name = Text(label, "map-editor-object-contents__match-label");
                name.pickingMode = PickingMode.Ignore;
                match.Add(name);
                _matches.Add(match);
            }

            // What was picked stays picked while it still matches; otherwise the best match is.
            if (found.Count == 0)
                Pick(null, null);
            else if (found.All(match => match.AssetName != _picked))
                Pick(found[0].AssetName, found[0].Label);
            else
                Pick(_picked, _pickedLabel);
        }

        private void RefreshAddButton()
        {
            int amount = Amount(_amount.value);
            _add.SetEnabled(_picked != null);
            _add.text = _picked == null ? "ADD" : $"ADD {amount} × {_pickedLabel}";
        }

        private void Add(string assetName, string path, int amount)
        {
            if (string.IsNullOrEmpty(assetName) || string.IsNullOrEmpty(path))
                return;

            _send(new ObjectContentsEdit
            {
                Path = path,
                Action = (byte)ObjectContentsAction.Add,
                Amount = Mathf.Clamp(amount, 1, ObjectContents.MaxAdd),
                AssetName = assetName,
            });
        }

        private void Send(ObjectContentsRow row, ObjectContentsAction action, int amount) =>
            _send(new ObjectContentsEdit { Path = row.Path, Action = (byte)action, Amount = amount, AssetName = string.Empty });

        private string LabelOf(string path)
        {
            foreach (ObjectContentsRow row in _rows)
            {
                // The object's only storage needs no name: it is the object in the panel's title.
                if (row.Path == path)
                    return row.IsStorage && row.Depth == 0 && _rows.Count(other => other.IsStorage) == 1 ? null : row.Label;

                if (!row.IsStorage && row.AddPath == path)
                    return row.Label;
            }

            return null;
        }

        /// <summary>The item's palette icon in a fixed square, empty when it has none, so names stay lined up.</summary>
        private VisualElement Icon(string assetName)
        {
            VisualElement icon = new() { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("map-editor-object-contents__icon");
            Sprite sprite = string.IsNullOrEmpty(assetName) ? null : _iconOf?.Invoke(assetName);
            if (sprite != null)
                icon.style.backgroundImage = new StyleBackground(sprite);

            return icon;
        }

        private VisualElement UnderPointer()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null || Root.panel == null)
                return null;

            Vector2 screen = mouse.position.ReadValue();
            return Root.panel.Pick(RuntimePanelUtils.ScreenToPanel(Root.panel, new Vector2(screen.x, Screen.height - screen.y)));
        }

        private bool IsTyping() =>
            Root.focusController?.focusedElement is VisualElement focused
            && (_search.Contains(focused) || _amount.Contains(focused) || focused == _search || focused == _amount);

        private TextField TextBox(string name, string className)
        {
            TextField box = new() { name = name };
            box.AddToClassList("map-editor-object-settings__value");
            box.AddToClassList(className);
            box.RegisterCallback<FocusInEvent>(_ => _textEntry.Enter());
            box.RegisterCallback<FocusOutEvent>(_ => _textEntry.Exit());
            return box;
        }

        /// <summary>The storage an item path's item sits in: the path without its last slot.</summary>
        private static string StorageOf(string itemPath)
        {
            int slot = itemPath?.LastIndexOf('@') ?? -1;
            return slot > 0 ? itemPath[..slot] : null;
        }

        private static int Amount(string text) =>
            int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int amount)
                ? Mathf.Clamp(amount, 1, ObjectContents.MaxAdd)
                : 1;

        private static VisualElement Line(ObjectContentsRow row, string className)
        {
            VisualElement line = Element("object-contents-" + row.Path, "map-editor-object-contents__row");
            line.AddToClassList(className);
            line.style.paddingLeft = row.Depth * IndentPerDepth;
            return line;
        }

        private static Button RowButton(ObjectContentsRow row, string suffix, string text, string tooltip, Action clicked)
        {
            Button button = new(clicked) { name = "object-contents-" + row.Path + "-" + suffix, text = text, tooltip = tooltip };
            button.AddToClassList("map-editor-object-settings__step");
            return button;
        }

        private static VisualElement Element(string name, string className)
        {
            VisualElement element = new() { name = name };
            element.AddToClassList(className);
            return element;
        }

        private static Label Text(string text, string className)
        {
            Label label = new(text);
            label.AddToClassList(className);
            return label;
        }

        private static int Step() => Keyboard.current != null && Keyboard.current.shiftKey.isPressed ? FastStep : 1;

        private static string Shape(ObjectContentsRow[] rows)
        {
            StringBuilder shape = new();
            foreach (ObjectContentsRow row in rows)
                shape.Append(row.Path).Append(':').Append(row.Label).Append(':').Append(row.Count).Append(':').Append(row.AddPath)
                    .Append(':').Append(row.Preset).Append(':').Append(row.PresetCount).Append('|');

            return shape.ToString();
        }
    }
}
