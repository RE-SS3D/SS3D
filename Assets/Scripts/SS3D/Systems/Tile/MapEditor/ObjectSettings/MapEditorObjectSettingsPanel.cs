using System;
using System.Collections.Generic;
using System.Globalization;
using FishNet;
using FishNet.Managing;
using FishNet.Managing.Client;
using FishNet.Transporting;
using SS3D.Data.Persistence;
using SS3D.Systems.Inputs;
using SS3D.Systems.Tile.MapEditor.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.ObjectSettings
{
    /// <summary>
    /// The Select tool's Settings panel (owner, 2026-12-13: "edit properties of machines from the Select tool"): clicking a
    /// placed object asks the server for its <see cref="IEditableSetup"/> fields and lists them by component, a switch per
    /// bool, a stepper per number (− and +, ten steps with Shift, MIN and MAX, or type a value) and a button per choice.
    /// Each change goes to the server as one <see cref="ObjectSettingsEdit"/>, which answers with the fields as they now
    /// stand. Below the fields, a storage's contents (<see cref="MapEditorObjectContentsSection"/>). Hidden for objects
    /// with nothing to set and no storage, and when the selection clears.
    /// </summary>
    public sealed class MapEditorObjectSettingsPanel : IDisposable
    {
        /// <summary>How often an open panel re-reads its object, so an undo or another editor's change shows.</summary>
        private const float RefreshSeconds = 1.5f;

        private readonly VisualElement _panel;

        /// <summary>The header and fields; rebuilt when their shape changes, while the contents below keep their search box.</summary>
        private readonly VisualElement _body;
        private readonly MapEditorObjectContentsSection _contents;
        private readonly Action<string> _toast;

        /// <summary>Each number row's latest value, which its − and + step from.</summary>
        private readonly Dictionary<string, string> _values = new();

        /// <summary>Held while a number box has focus, so typed digits don't switch tools (1–5) or reach other hotkeys.</summary>
        private readonly InputTextEntryScope _textEntry = new();
        private ClientManager _client;
        private int _objectId = -1;
        private float _sinceRefresh;
        private string _renderedShape;

        /// <param name="catalog">The palette, which the contents' Add box searches for items; null leaves it finding nothing.</param>
        /// <param name="toast">Shows the server's word on a contents edit ("doesn't fit").</param>
        public MapEditorObjectSettingsPanel(VisualElement layer, MapEditorCatalog catalog = null, Action<string> toast = null)
        {
            _panel = new VisualElement { name = "object-settings", pickingMode = PickingMode.Position };
            _panel.AddToClassList("map-editor-object-settings");
            _panel.style.display = DisplayStyle.None;
            _body = new VisualElement { name = "object-settings-body" };
            _panel.Add(_body);
            _contents = new MapEditorObjectContentsSection(_textEntry,
                (term, max) => catalog != null ? catalog.SearchItems(term, max) : Array.Empty<(string, string)>(), SendContents,
                IconOf);
            _panel.Add(_contents.Root);
            _toast = toast;
            layer?.Add(_panel);
        }

        /// <summary>The Contents section, for tests and pilots.</summary>
        public MapEditorObjectContentsSection Contents => _contents;

        /// <summary>Whether the panel is still in the editor's view (a reopened editor builds a new one).</summary>
        public bool IsAttached => _panel.panel != null;

        /// <summary>The object shown, or -1.</summary>
        public int ObjectId => _objectId;

        /// <summary>Whether the panel is on screen (the object had something to set).</summary>
        public bool IsShown => _panel.style.display == DisplayStyle.Flex;

        /// <summary>Shows <paramref name="objectId"/>'s settings once the server answers.</summary>
        public void Show(int objectId)
        {
            if (!Bind())
                return;

            if (objectId != _objectId)
                _contents.Clear();

            _objectId = objectId;
            _renderedShape = null;
            _sinceRefresh = 0f;
            _client.Broadcast(new ObjectSettingsRequest { ObjectId = objectId });
        }

        public void Hide()
        {
            // A focused box removed from the tree may never see its FocusOutEvent.
            _textEntry.Exit();
            _objectId = -1;
            _renderedShape = null;
            _values.Clear();
            _panel.style.display = DisplayStyle.None;
            _body.Clear();
            _contents.Clear();
        }

        /// <summary>Every frame the Select tool runs.</summary>
        public void Update(float deltaTime)
        {
            if (_objectId < 0 || !IsShown)
                return;

            _contents.Update();

            _sinceRefresh += deltaTime;
            if (_sinceRefresh < RefreshSeconds || _client == null)
                return;

            _sinceRefresh = 0f;
            _client.Broadcast(new ObjectSettingsRequest { ObjectId = _objectId });
        }

        public void Dispose()
        {
            _textEntry.Exit();
            if (_client != null)
            {
                _client.UnregisterBroadcast<ObjectSettingsReply>(HandleReply);
                _client = null;
            }

            _panel.RemoveFromHierarchy();
        }

        private bool Bind()
        {
            if (_client != null)
                return true;

            if (NetworkManager.Instances.Count == 0 || InstanceFinder.ClientManager == null)
                return false;

            _client = InstanceFinder.ClientManager;
            _client.RegisterBroadcast<ObjectSettingsReply>(HandleReply);
            return true;
        }

        private void HandleReply(ObjectSettingsReply reply, Channel channel)
        {
            if (reply.ObjectId != _objectId)
                return;

            if (!string.IsNullOrEmpty(reply.Notice))
                _toast?.Invoke(reply.Notice);

            if (!string.IsNullOrEmpty(reply.Refusal))
            {
                Render(reply.Title, Array.Empty<ObjectSettingsField>(), reply.Refusal);
                _contents.Render(Array.Empty<ObjectContentsRow>());
                return;
            }

            ObjectSettingsField[] fields = reply.Fields ?? Array.Empty<ObjectSettingsField>();
            ObjectContentsRow[] contents = reply.Contents ?? Array.Empty<ObjectContentsRow>();
            if (fields.Length == 0 && contents.Length == 0)
            {
                Hide();
                return;
            }

            Render(reply.Title, fields, null);
            _contents.Render(contents);
        }

        private void Render(string title, ObjectSettingsField[] fields, string refusal)
        {
            // The same fields with new values only update in place, so an open text box keeps its caret.
            foreach (ObjectSettingsField field in fields)
                _values[RowName(field)] = field.Value;

            string shape = Shape(title, fields, refusal);
            if (shape == _renderedShape && TryUpdateValues(fields))
                return;

            _renderedShape = shape;
            if (_panel.focusController?.focusedElement is VisualElement focused && _body.Contains(focused))
                _textEntry.Exit();

            _body.Clear();
            _panel.style.display = DisplayStyle.Flex;

            VisualElement header = Element("map-editor-object-settings__header");
            header.Add(Text("SETTINGS", "map-editor-object-settings__title"));
            header.Add(Text(title ?? string.Empty, "map-editor-object-settings__object"));
            Button close = new(Hide) { name = "object-settings-close", text = "×", tooltip = "Close" };
            close.AddToClassList("map-editor-object-settings__close");
            header.Add(close);
            _body.Add(header);

            if (!string.IsNullOrEmpty(refusal))
            {
                _body.Add(Text(refusal, "map-editor-object-settings__refusal"));
                return;
            }

            string group = null;
            foreach (ObjectSettingsField field in fields)
            {
                if (field.Group != group)
                {
                    group = field.Group;
                    _body.Add(Text(group, "map-editor-object-settings__group"));
                }

                _body.Add(BuildRow(field));
            }
        }

        private VisualElement BuildRow(ObjectSettingsField field)
        {
            string rowName = RowName(field);
            switch ((SetupFieldKind)field.Kind)
            {
                case SetupFieldKind.Toggle:
                {
                    var row = new MapEditorView.SwitchRow(field.Label, field.Value == "true") { name = rowName };
                    row.ValueChanged += on => Send(field, on ? "true" : "false");
                    return row;
                }

                case SetupFieldKind.Choice:
                {
                    VisualElement row = Row(rowName, field.Label);
                    VisualElement choices = Element("map-editor-object-settings__choices");
                    for (int i = 0; i < field.Choices.Length; i++)
                    {
                        string value = field.ChoiceValues[i];
                        Button choice = new(() => Send(field, value)) { name = rowName + "-" + field.Choices[i], text = Words(field.Choices[i]) };
                        choice.AddToClassList("map-editor-object-settings__choice");
                        choice.EnableInClassList("map-editor-object-settings__choice--on", value == field.Value);
                        choices.Add(choice);
                    }

                    row.Add(choices);
                    return row;
                }

                default:
                {
                    VisualElement row = Row(rowName, field.Label);
                    VisualElement stepper = Element("map-editor-object-settings__stepper");
                    stepper.Add(StepButton(field, "MIN", () => field.Min));
                    stepper.Add(StepButton(field, "−", () => Current(field) - field.Step * Multiplier()));
                    TextField value = new() { name = rowName + "-value", value = field.Value, isDelayed = true };
                    value.AddToClassList("map-editor-object-settings__value");
                    value.RegisterValueChangedCallback(evt => Send(field, evt.newValue.Trim()));
                    value.RegisterCallback<FocusInEvent>(_ => _textEntry.Enter());
                    value.RegisterCallback<FocusOutEvent>(_ => _textEntry.Exit());
                    stepper.Add(value);
                    stepper.Add(StepButton(field, "+", () => Current(field) + field.Step * Multiplier()));
                    stepper.Add(StepButton(field, "MAX", () => field.Max));
                    if (!string.IsNullOrEmpty(field.Unit))
                        stepper.Add(Text(field.Unit, "map-editor-object-settings__unit"));

                    row.Add(stepper);
                    return row;
                }
            }
        }

        private Button StepButton(ObjectSettingsField field, string text, Func<float> next)
        {
            Button button = new(() => Send(field, next().ToString("R", CultureInfo.InvariantCulture)))
            {
                name = RowName(field) + "-" + text switch { "−" => "dec", "+" => "inc", _ => text.ToLowerInvariant() },
                text = text,
            };
            button.AddToClassList("map-editor-object-settings__step");
            return button;
        }

        private bool TryUpdateValues(ObjectSettingsField[] fields)
        {
            foreach (ObjectSettingsField field in fields)
            {
                VisualElement row = _panel.Q(RowName(field));
                if (row == null)
                    return false;

                switch ((SetupFieldKind)field.Kind)
                {
                    case SetupFieldKind.Toggle when row is MapEditorView.SwitchRow toggle:
                        toggle.SetValueWithoutNotify(field.Value == "true");
                        break;
                    case SetupFieldKind.Choice:
                        for (int i = 0; i < field.Choices.Length; i++)
                        {
                            row.Q<Button>(RowName(field) + "-" + field.Choices[i])
                                ?.EnableInClassList("map-editor-object-settings__choice--on", field.ChoiceValues[i] == field.Value);
                        }

                        break;
                    case SetupFieldKind.Number:
                        TextField value = row.Q<TextField>(RowName(field) + "-value");
                        if (value != null && value.focusController?.focusedElement != value)
                            value.SetValueWithoutNotify(field.Value);
                        break;
                    default:
                        return false;
                }
            }

            return true;
        }

        private float Current(ObjectSettingsField field) =>
            Parse(_values.TryGetValue(RowName(field), out string value) ? value : field.Value);

        private void Send(ObjectSettingsField field, string value)
        {
            if (_client == null || _objectId < 0)
                return;

            _sinceRefresh = 0f;
            _client.Broadcast(new ObjectSettingsEdit { ObjectId = _objectId, Key = field.Key, Field = field.Field, Value = value ?? string.Empty });
        }

        /// <summary>The palette's icon for an item asset.</summary>
        private static Sprite IconOf(string assetName) =>
            SS3D.Core.SubSystems.TryGet(out TileSubSystem tiles) ? tiles.GetSavedAsset(null, assetName)?.icon : null;

        private void SendContents(ObjectContentsEdit edit)
        {
            if (_client == null || _objectId < 0)
                return;

            _sinceRefresh = 0f;
            edit.ObjectId = _objectId;
            _client.Broadcast(edit);
        }

        /// <summary>A choice's name as words: "CargoBay" reads "Cargo Bay".</summary>
        private static string Words(string name)
        {
            System.Text.StringBuilder words = new();
            for (int i = 0; i < name.Length; i++)
            {
                if (i > 0 && char.IsUpper(name[i]) && char.IsLower(name[i - 1]))
                    words.Append(' ');
                words.Append(name[i]);
            }

            return words.ToString();
        }

        private static float Multiplier() => Keyboard.current != null && Keyboard.current.shiftKey.isPressed ? 10f : 1f;

        private static float Parse(string text) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ? value : 0f;

        private static string RowName(ObjectSettingsField field) => "object-setting-" + field.Key + "-" + field.Field;

        private static string Shape(string title, ObjectSettingsField[] fields, string refusal)
        {
            var shape = new System.Text.StringBuilder(title).Append('|').Append(refusal);
            foreach (ObjectSettingsField field in fields)
                shape.Append('|').Append(field.Key).Append('.').Append(field.Field).Append(':').Append(field.Kind);

            return shape.ToString();
        }

        private static VisualElement Row(string name, string label)
        {
            VisualElement row = Element("map-editor-object-settings__row");
            row.name = name;
            row.Add(Text(label, "map-editor-object-settings__label"));
            return row;
        }

        private static VisualElement Element(string className)
        {
            VisualElement element = new();
            element.AddToClassList(className);
            return element;
        }

        private static Label Text(string text, string className)
        {
            Label label = new(text);
            label.AddToClassList(className);
            return label;
        }
    }
}
