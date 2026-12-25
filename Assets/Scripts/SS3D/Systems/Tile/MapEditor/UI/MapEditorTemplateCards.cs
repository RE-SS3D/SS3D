using SS3D.Systems.Inputs;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>
    /// The cards of the Templates dock: name along the top (a star when official), the picture, its size and seats under it.
    /// The held one fills with its kind's colour; hovering one shows what can be done to it.
    /// </summary>
    internal sealed class MapEditorTemplateCards
    {
        private readonly MapEditorTileGroups _model;
        private readonly MapEditorIconsSo _icons;
        private readonly InputTextEntryScope _textEntry;
        private readonly Action _redraw;
        private string _renaming;
        private string _newName;
        private string _deleting;

        /// <param name="redraw">A card changed by itself (a rename started, a delete waits): build the cards again.</param>
        public MapEditorTemplateCards(MapEditorTileGroups model, MapEditorIconsSo icons, InputTextEntryScope textEntry, Action redraw)
        {
            _model = model;
            _icons = icons;
            _textEntry = textEntry;
            _redraw = redraw;
        }

        /// <summary>Ends a rename and a delete that waits for its second click.</summary>
        public void Calm()
        {
            _renaming = null;
            _deleting = null;
            _textEntry.Exit();
        }

        /// <summary>The first card: a new template, from a box dragged on the map.</summary>
        public VisualElement BuildCreate()
        {
            string style = MapEditorTemplateLook.StyleOf(_model.Use);
            Button card = new(() =>
            {
                Calm();
                _model.Drop();
            })
            {
                name = "template-new",
                tooltip = "Drag a box on the map to save it",
            };
            card.AddToClassList("map-editor-template");
            card.AddToClassList("map-editor-template--create");
            card.Add(MapEditorTemplateLook.Fill(style, "map-editor-template__edge"));
            card.Add(MapEditorTemplateLook.Text("+", "map-editor-template__plus"));
            card.Add(MapEditorTemplateLook.Text(_model.Use == TileGroupUse.Shuttle ? "New shuttle" : "New room", "map-editor-template__create-label"));
            return card;
        }

        public VisualElement Build(TileGroupSummary template)
        {
            TemplateKind kind = TemplateKind.Get(template.Use, template.Kind);
            bool held = _model.Held?.Name == template.Name;
            bool renaming = _renaming == template.Name;

            VisualElement card = new() { name = "template-" + template.Name, pickingMode = PickingMode.Position };
            card.AddToClassList("map-editor-template");
            card.EnableInClassList("map-editor-template--active", held);
            card.EnableInClassList("map-editor-template--deleting", _deleting == template.Name);
            card.EnableInClassList("map-editor-tpl-edge--" + kind.Style, held);
            if (held)
                card.Add(MapEditorTemplateLook.Fill(kind.Style, "map-editor-template__wash"));
            card.Add(MapEditorTemplateLook.Fill(kind.Style, "map-editor-template__edge"));

            VisualElement band = new() { pickingMode = PickingMode.Ignore };
            band.AddToClassList("map-editor-template__band");
            band.Add(MapEditorTemplateLook.Fill(kind.Style, "map-editor-template__band-fill"));
            band.Add(MapEditorTemplateLook.Icon(_icons, kind.IconPath, "map-editor-template__kind", kind.Style));
            band.Add(renaming ? BuildRename(template) : MapEditorTemplateLook.Text(template.Name, "map-editor-template__name"));
            if (template.Official && !renaming)
                band.Add(MapEditorTemplateLook.Icon(_icons, MapEditorIconsSo.Paths.TemplateOfficial, "map-editor-template__official"));
            card.Add(band);
            card.Add(MapEditorTemplateLook.Picture(template, "map-editor-template__picture"));
            card.Add(BuildFoot(template));
            if (!renaming && !_model.IsLocked(template))
                card.Add(BuildActions(template));

            card.RegisterCallback<ClickEvent>(_ =>
            {
                if (_renaming == template.Name)
                    return;

                Calm();
                if (_model.Held?.Name == template.Name)
                    _model.Drop();
                else
                    _model.Hold(template);
            });
            card.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                if (_deleting != template.Name)
                    return;

                _deleting = null;
                _redraw();
            });
            return card;
        }

        private VisualElement BuildFoot(TileGroupSummary template)
        {
            VisualElement foot = new() { pickingMode = PickingMode.Ignore };
            foot.AddToClassList("map-editor-template__foot");
            foot.Add(MapEditorTemplateLook.Text(MapEditorTemplateLook.SizeOf(template), "map-editor-template__size"));
            if (template.Use != TileGroupUse.Shuttle)
                return foot;

            VisualElement seats = new() { pickingMode = PickingMode.Ignore };
            seats.AddToClassList("map-editor-template__seats");
            seats.Add(MapEditorTemplateLook.Icon(_icons, MapEditorIconsSo.Paths.TemplateSeats, "map-editor-template__seat-icon"));
            seats.Add(MapEditorTemplateLook.Text(template.Seats.ToString(), "map-editor-template__seat-count"));
            foot.Add(seats);
            return foot;
        }

        private VisualElement BuildActions(TileGroupSummary template)
        {
            VisualElement actions = new() { pickingMode = PickingMode.Position };
            actions.AddToClassList("map-editor-template__actions");
            if (_deleting == template.Name)
            {
                Button sure = new() { text = "Sure?", name = "template-delete-sure", tooltip = "Click again to delete" };
                sure.AddToClassList("map-editor-template__sure");
                OnClick(sure, () =>
                {
                    Calm();
                    _model.Edit(template.Name, TileGroupEdit.Delete);
                });
                actions.Add(sure);
                return actions;
            }

            if (_model.CanEditOfficial)
            {
                AddAction(actions, MapEditorIconsSo.Paths.TemplateOfficial,
                    template.Official ? "Official: ships with the game. Click to make it yours again" : "Make official: ships with the game",
                    () => _model.Edit(template.Name, template.Official ? TileGroupEdit.MakeUnofficial : TileGroupEdit.MakeOfficial));
            }

            AddAction(actions, MapEditorIconsSo.Paths.TemplateRename, "Rename", () =>
            {
                _deleting = null;
                _renaming = _newName = template.Name;
                _redraw();
            });
            AddAction(actions, MapEditorIconsSo.Paths.TemplateSaveOver, "Save over: drag a new box", () =>
            {
                Calm();
                _model.SaveOver(template);
            });
            AddAction(actions, MapEditorIconsSo.Paths.Delete, "Delete", () =>
            {
                _renaming = null;
                _deleting = template.Name;
                _redraw();
            }).AddToClassList("map-editor-template__action--danger");
            return actions;
        }

        private Button AddAction(VisualElement actions, string iconPath, string tooltip, Action act)
        {
            Button button = new() { tooltip = tooltip };
            button.AddToClassList("map-editor-template__action");
            button.Add(MapEditorTemplateLook.Icon(_icons, iconPath, "map-editor-template__action-icon"));
            OnClick(button, act);
            actions.Add(button);
            return button;
        }

        /// <summary>The name to type over: Enter keeps it; Escape or clicking elsewhere leaves the old one.</summary>
        private VisualElement BuildRename(TileGroupSummary template)
        {
            TextField field = new() { name = "template-rename", maxLength = TileGroupStore.MaxNameLength, value = _newName };
            field.AddToClassList("map-editor-template__rename");
            field.RegisterCallback<FocusInEvent>(_ => _textEntry.Enter());
            field.RegisterCallback<FocusOutEvent>(_ =>
            {
                _textEntry.Exit();
                if (field.panel == null || _renaming != template.Name)
                    return;

                _renaming = null;
                field.schedule.Execute(_redraw);
            });
            field.RegisterValueChangedCallback(evt => _newName = evt.newValue);
            field.RegisterCallback<ClickEvent>(evt => evt.StopPropagation());
            field.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode is not (KeyCode.Return or KeyCode.KeypadEnter or KeyCode.Escape))
                    return;

                evt.StopPropagation();
                string name = evt.keyCode == KeyCode.Escape ? null : TileGroupStore.CleanName(_newName);
                Calm();
                if (name != null && name != template.Name)
                    _model.Edit(template.Name, TileGroupEdit.Rename, name);
                field.schedule.Execute(_redraw);
            }, TrickleDown.TrickleDown);
            field.RegisterCallback<AttachToPanelEvent>(_ => field.schedule.Execute(() =>
            {
                field.Focus();
                field.SelectAll();
            }));
            return field;
        }

        /// <summary>A click on a card's button is not also one on the card.</summary>
        private static void OnClick(Button button, Action act) => button.RegisterCallback<ClickEvent>(evt =>
        {
            evt.StopPropagation();
            act();
        });
    }
}
