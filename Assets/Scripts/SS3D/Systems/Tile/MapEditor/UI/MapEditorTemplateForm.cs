using SS3D.Systems.Inputs;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>
    /// The Templates tool's save form, over its dock while a box is open: the picture of what would be saved, room or
    /// shuttle, its kind, the shuttle's docking door, and the name.
    /// </summary>
    internal sealed class MapEditorTemplateForm
    {
        private readonly MapEditorViewModel _vm;
        private readonly MapEditorIconsSo _icons;
        private readonly InputTextEntryScope _textEntry = new();
        private VisualElement _panel;
        private VisualElement _top;
        private TextField _name;
        private Button _save;
        private TemplateDraft _shown;

        public MapEditorTemplateForm(MapEditorViewModel viewModel, MapEditorIconsSo icons)
        {
            _vm = viewModel;
            _icons = icons;
        }

        private MapEditorTileGroups Model => _vm.TileGroups;

        public void Build(VisualElement parent)
        {
            _panel = new VisualElement { name = "template-form", pickingMode = PickingMode.Position };
            _panel.AddToClassList("map-editor-template-form");
            _panel.AddToClassList("map-editor-area-form");
            _panel.style.display = DisplayStyle.None;

            // The name field stays while the rest is drawn again, so typing goes on through an answer from the server.
            _top = new VisualElement { pickingMode = PickingMode.Ignore };
            _panel.Add(_top);

            VisualElement row = Row("map-editor-template-form__save-row");
            _name = new TextField { name = "template-name", maxLength = TileGroupStore.MaxNameLength };
            _name.textEdition.placeholder = "Name";
            _name.AddToClassList("map-editor-area-field");
            _name.AddToClassList("map-editor-template-form__name");
            _name.RegisterCallback<FocusInEvent>(_ => _textEntry.Enter());
            _name.RegisterCallback<FocusOutEvent>(_ => _textEntry.Exit());
            _name.RegisterValueChangedCallback(evt =>
            {
                if (Model.Draft != null)
                    Model.Draft.Name = evt.newValue;
                RefreshSave();
            });
            _name.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode is not (KeyCode.Return or KeyCode.KeypadEnter))
                    return;

                evt.StopPropagation();
                if (_save.enabledSelf)
                    Model.SaveDraft();
            }, TrickleDown.TrickleDown);
            row.Add(_name);

            _save = new Button(Model.SaveDraft) { name = "template-save", text = "Save" };
            _save.AddToClassList("map-editor-action-btn");
            _save.AddToClassList("map-editor-action-btn--primary");
            _save.AddToClassList("map-editor-template-form__save");
            row.Add(_save);
            _panel.Add(row);

            _panel.RegisterCallback<AttachToPanelEvent>(_ => Model.Changed += Refresh);
            _panel.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                Model.Changed -= Refresh;
                _textEntry.Exit();
            });
            parent.Add(_panel);
        }

        /// <summary>The form sits just over the dock, whatever size that is.</summary>
        public void PlaceAbove(float dockTop) => _panel.style.bottom = dockTop;

        public void Refresh()
        {
            TemplateDraft draft = _vm.ShowsTemplates && !_vm.HideUI ? Model.Draft : null;
            _panel.style.display = draft != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (draft == null)
            {
                _shown = null;
                _textEntry.Exit();
                return;
            }

            if (_shown != draft)
            {
                _shown = draft;
                _name.SetValueWithoutNotify(draft.Name);
            }

            _top.Clear();
            _top.Add(MapEditorTemplateLook.Fill(draft.Kind.Style, "map-editor-template-form__edge"));
            _top.Add(BuildHeader(draft));
            _top.Add(draft.Preview is { Template: { Kinds: not null } } preview
                ? MapEditorTemplateLook.Picture(preview.Template, "map-editor-template-form__picture")
                : Row("map-editor-template-form__picture"));
            _top.Add(BuildUses(draft));
            _top.Add(BuildKinds(draft));
            if (BuildDock(draft) is { } dock)
                _top.Add(dock);
            RefreshSave();
        }

        private static VisualElement Row(params string[] classes)
        {
            VisualElement row = new() { pickingMode = PickingMode.Ignore };
            foreach (string name in classes)
                row.AddToClassList(name);
            return row;
        }

        private VisualElement BuildHeader(TemplateDraft draft)
        {
            VisualElement header = Row("map-editor-template-form__header");
            header.Add(MapEditorTemplateLook.Text(draft.Over == null ? "New template" : "Save over", "map-editor-template-form__title"));
            if (draft.Preview is { Template: { Kinds: not null } } preview)
                header.Add(MapEditorTemplateLook.Text(MapEditorTemplateLook.SizeOf(preview.Template), "map-editor-template__size"));
            header.Add(MapEditorChrome.CloseButton(Model.Drop));
            return header;
        }

        private VisualElement BuildUses(TemplateDraft draft)
        {
            VisualElement row = Row("map-editor-template-form__row");
            row.Add(BuildPick("Room", MapEditorIconsSo.Paths.Room, MapEditorTemplateLook.RoomStyle, draft.Use == TileGroupUse.Room,
                () => Model.SetDraftUse(TileGroupUse.Room), "map-editor-template-form__pick--use"));
            row.Add(BuildPick("Shuttle", MapEditorIconsSo.Paths.TemplateShuttle, MapEditorTemplateLook.ShuttleStyle, draft.Use == TileGroupUse.Shuttle,
                () => Model.SetDraftUse(TileGroupUse.Shuttle), "map-editor-template-form__pick--use"));
            return row;
        }

        private VisualElement BuildKinds(TemplateDraft draft)
        {
            VisualElement row = Row("map-editor-template-form__row", "map-editor-template-form__row--kinds");
            foreach (TemplateKind kind in TemplateKind.Of(draft.Use))
                row.Add(BuildPick(kind.Id, kind.IconPath, kind.Style, draft.Kind == kind, () => Model.SetDraftKind(kind)));
            return row;
        }

        private Button BuildPick(string label, string iconPath, string style, bool on, Action pick, string extraClass = null)
        {
            Button button = new(pick) { name = "template-pick-" + label };
            button.AddToClassList("map-editor-template-form__pick");
            if (extraClass != null)
                button.AddToClassList(extraClass);
            button.AddToClassList("map-editor-tpl-edge--" + style);
            button.EnableInClassList("map-editor-template-form__pick--on", on);
            if (on)
                button.Add(MapEditorTemplateLook.Fill(style, "map-editor-template-form__pick-fill"));
            button.Add(MapEditorTemplateLook.Icon(_icons, iconPath, "map-editor-template-form__pick-icon", style));
            button.Add(MapEditorTemplateLook.Text(label, "map-editor-template-form__pick-label"));
            return button;
        }

        /// <summary>The docking door a shuttle has, needs picking, or lacks; or why the box can't be saved at all.</summary>
        private VisualElement BuildDock(TemplateDraft draft)
        {
            if (draft.Preview is not { } preview)
                return null;

            bool refused = preview.Template.Kinds == null;
            if (!refused && draft.Use == TileGroupUse.Room)
                return null;

            (string state, string text) = refused ? ("none", preview.Refusal)
                : draft.Doors.Count == 0 ? ("none", "No door on the hull")
                : draft.Dock == null ? ("pick", $"Click the docking door ({draft.Doors.Count})")
                : ("ok", "Docking door");
            VisualElement row = Row("map-editor-template-form__dock", "map-editor-template-form__dock--" + state);
            row.Add(MapEditorTemplateLook.Icon(_icons, MapEditorIconsSo.Paths.TemplateDoor, "map-editor-template-form__dock-icon"));
            row.Add(MapEditorTemplateLook.Text(text ?? string.Empty, "map-editor-template-form__dock-label"));
            return row;
        }

        private void RefreshSave()
        {
            if (Model.Draft is not { } draft)
                return;

            string name = TileGroupStore.CleanName(draft.Name);
            TileGroupSummary? same = name != null ? Model.Find(name) : null;
            bool locked = same is { } taken && Model.IsLocked(taken);
            _save.text = locked ? "Official name" : same != null ? "Replace" : "Save";
            _save.SetEnabled(name != null && draft.IsReady && !locked);
        }
    }
}
