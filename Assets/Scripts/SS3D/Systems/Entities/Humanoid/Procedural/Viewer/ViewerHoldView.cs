using System;
using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inputs;
using SS3D.Systems.Tile.MapEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UIElements;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Item holds panel, in UI Toolkit with the UI bible's editor look (tokens, near-solid plates, caps labels, one colour
    /// per category): the item browser on the left, the editor on the right, the tools along the top. It holds no state of
    /// its own beyond what is typed or scrolled; <see cref="ViewerHoldSetup"/> does, and every frame this follows it.
    /// </summary>
    internal sealed partial class ViewerHoldView
    {
        private const string StylePath = "Assets/Content/Systems/UI/ItemHolds/ItemHolds.uss";
        /// <summary>The classes that give a tool or a choice its colour start with this (<c>ih-hue-move</c>); the stylesheet defines them.</summary>
        private const string HuePrefix = "ih-hue-";
        private const string PanelSettingsPath = "Assets/Content/Systems/UI/Interactions/RadialInteractionMenu/HudOverlayPanelSettings.asset";

        private static readonly (string Label, ViewerHands Hands)[] HandChoices =
        {
            ("RIGHT", ViewerHands.Right), ("BOTH", ViewerHands.Both), ("LEFT", ViewerHands.Left),
        };

        private readonly ViewerHoldSetup _setup;
        private readonly ProceduralAnimationViewer _viewer;
        private readonly List<Action> _refreshers = new();
        private readonly List<Action> _dynamic = new();
        private readonly List<RowView> _rows = new();

        private GameObject _host;
        private UIDocument _document;
        private VisualElement _root;
        private VisualElement _list;
        private TextField _search;
        private VisualElement _categoryChips;
        private bool _visible;
        private bool _scrollPending;
        private string _builtFilter = "\0";
        private MapEditorSubcategory? _builtCategory;
        private int _builtTotal = -1;

        internal ViewerHoldView(ViewerHoldSetup setup, ProceduralAnimationViewer viewer)
        {
            _setup = setup;
            _viewer = viewer;
        }

        /// <summary>The panel is showing (H hides it).</summary>
        internal bool Visible => _visible;

        /// <summary>A text field has the keyboard, so the viewer's keys wait.</summary>
        internal bool IsTyping
        {
            get
            {
                if (!_visible || _root == null || _root.panel == null)
                {
                    return false;
                }

                return _root.panel.focusController?.focusedElement is VisualElement focused && IsTextInput(focused);
            }
        }

        /// <summary>A number box has the keyboard (Ctrl+Z then undoes the hold edit instead of waiting on the box).</summary>
        internal bool IsTypingNumber
        {
            get
            {
                if (!_visible || _root == null || _root.panel == null)
                {
                    return false;
                }

                for (VisualElement current = _root.panel.focusController?.focusedElement as VisualElement; current != null; current = current.parent)
                {
                    if (current.ClassListContains("ih-num"))
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <summary>Takes the keyboard back from whatever text box has it.</summary>
        internal void Unfocus()
        {
            if (_root != null && _root.panel != null)
            {
                _root.panel.focusController?.focusedElement?.Blur();
            }
        }

        private static bool IsTextInput(VisualElement element)
        {
            for (VisualElement current = element; current != null; current = current.parent)
            {
                if (current.ClassListContains("unity-base-text-field__input"))
                {
                    return true;
                }
            }

            return false;
        }

        internal void Show()
        {
            Build();
            _visible = true;
            _root.style.display = DisplayStyle.Flex;
            _builtTotal = -1;
            Tick();
            _root.schedule.Execute(() => _root.AddToClassList("is-in")).ExecuteLater(30);
        }

        internal void Hide()
        {
            _visible = false;
            if (_root != null)
            {
                _root.style.display = DisplayStyle.None;
                _root.RemoveFromClassList("is-in");
            }
        }

        internal void Toggle()
        {
            if (_visible)
            {
                Hide();
            }
            else
            {
                Show();
            }
        }

        /// <summary>True when <paramref name="screen"/> (Input System pixels, origin bottom left) is over one of the panels.</summary>
        internal bool IsOver(Vector2 screen)
        {
            if (!_visible || _root == null || _root.panel == null)
            {
                return false;
            }

            VisualElement picked = _root.panel.Pick(InputInterface.ScreenToPanel(_root.panel, screen));
            return picked != null && picked != _root;
        }

        /// <summary>Brings the chosen item into view in the list (after stepping with the keys).</summary>
        internal void ScrollToSelection()
        {
            _scrollPending = true;
        }

        /// <summary>Every frame: the list follows the search and category, and everything shown follows the setup's state.</summary>
        internal void Tick()
        {
            if (!_visible || _root == null)
            {
                return;
            }

            ViewerHoldCatalog catalog = _setup.Catalog;
            if (_builtFilter != catalog.Filter || _builtCategory != catalog.CategoryFilter || _builtTotal != catalog.Total)
            {
                _dynamic.Clear();
                RebuildCategories();
                RebuildList();
            }

            foreach (Action refresh in _refreshers)
            {
                refresh();
            }

            foreach (Action refresh in _dynamic)
            {
                refresh();
            }

            if (_scrollPending)
            {
                _scrollPending = false;
                ScrollToSelected();
            }

            if (UnityEngine.InputSystem.Mouse.current != null && UnityEngine.InputSystem.Mouse.current.leftButton.wasPressedThisFrame
                && IsTyping && !InputInterface.IsPointerOverInterface())
            {
                // A click in the view takes the keyboard back from the search.
                _root.panel.focusController.focusedElement?.Blur();
            }
        }

        private void Build()
        {
            if (_root != null)
            {
                return;
            }

            EnsureEventSystem();
            _host = new GameObject("Item holds panel");
            _host.transform.SetParent(_viewer.transform, false);
            _document = _host.AddComponent<UIDocument>();
            _document.panelSettings = MakePanelSettings();
            _document.sortingOrder = 300f;
            _root = _document.rootVisualElement;
            _root.AddToClassList("ih-root");
            _root.pickingMode = PickingMode.Ignore;
#if UNITY_EDITOR
            StyleSheet sheet = UnityEditor.AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
            if (sheet != null)
            {
                _root.styleSheets.Add(sheet);
            }
            else
            {
                UnityEngine.Debug.LogError($"[ViewerHoldView] {StylePath} is missing: the panel draws unstyled.");
            }
#endif
            BuildBar(_root);
            BuildScene(_root);
            BuildBrowser(_root);
            BuildEditor(_root);
            BuildHint(_root);
            InputInterface.RegisterDocument(_document);
        }

        private static PanelSettings MakePanelSettings()
        {
            PanelSettings settings = null;
#if UNITY_EDITOR
            PanelSettings shared = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (shared != null)
            {
                // A copy with the shell's theme, so the text draws, scaled to the Game view instead of to the screen's dpi.
                settings = UnityEngine.Object.Instantiate(shared);
            }
#endif
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<PanelSettings>();
            }

            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1600, 900);
            settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 0.5f;
            return settings;
        }

        /// <summary>UI Toolkit takes the pointer from an EventSystem; the viewer's scene has none until now.</summary>
        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null)
            {
                return;
            }

            GameObject events = new("EventSystem");
            events.AddComponent<EventSystem>();
            events.AddComponent<InputSystemUIInputModule>();
        }

        // Building blocks ----------------------------------------------------------------------------------------------

        private static VisualElement El(VisualElement parent, params string[] classes)
        {
            VisualElement element = new();
            AddClasses(element, classes);
            parent?.Add(element);
            return element;
        }

        private static Label Txt(VisualElement parent, string text, params string[] classes)
        {
            Label label = new(text) { pickingMode = PickingMode.Ignore };
            AddClasses(label, classes);
            parent?.Add(label);
            return label;
        }

        /// <summary>A button: a label with a click, so the runtime theme's button look never shows.</summary>
        private static Label Btn(VisualElement parent, string text, Action click, params string[] classes)
        {
            Label button = new(text);
            button.AddToClassList("ih-btn");
            AddClasses(button, classes);
            button.AddManipulator(new Clickable(() => click?.Invoke()));
            parent?.Add(button);
            return button;
        }

        private static void AddClasses(VisualElement element, string[] classes)
        {
            foreach (string name in classes)
            {
                if (!string.IsNullOrEmpty(name))
                {
                    element.AddToClassList(name);
                    if (name.StartsWith(HuePrefix, StringComparison.Ordinal))
                    {
                        // A class that names a hue also marks the element as one that shows it.
                        element.AddToClassList("ih-hued");
                    }
                }
            }
        }

        private static VisualElement Spacer(VisualElement parent)
        {
            VisualElement spacer = El(parent, "ih-spacer");
            spacer.pickingMode = PickingMode.Ignore;
            return spacer;
        }

        /// <summary>A row of choices, one on; <paramref name="tint"/> names a class for each (the hands' colours).</summary>
        private VisualElement Segmented(VisualElement parent, string[] labels, Func<int> get, Action<int> set, string[] tint = null, string extra = null)
        {
            VisualElement row = El(parent, "ih-seg", extra);
            List<Label> items = new();
            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                Label item = Btn(row, labels[i], () => set(index), "ih-seg__item", tint != null ? tint[i] : null);
                items.Add(item);
            }

            _refreshers.Add(() =>
            {
                int value = get();
                for (int i = 0; i < items.Count; i++)
                {
                    items[i].EnableInClassList("is-on", i == value);
                }
            });
            return row;
        }

        /// <summary>A number box whose letter, coloured by <paramref name="axis"/>, scrubs the value when dragged.</summary>
        private FloatField Number(VisualElement parent, string letter, string axis, Func<float> get, Action<float> set, string format)
        {
            FloatField field = new(letter) { formatString = format };
            field.AddToClassList("ih-num");
            field.AddToClassList(axis);
            field.RegisterValueChangedCallback(change => set(change.newValue));
            field.RegisterCallback<KeyDownEvent>(key =>
            {
                if (key.keyCode == KeyCode.Return || key.keyCode == KeyCode.KeypadEnter || key.keyCode == KeyCode.Escape)
                {
                    field.Blur();
                }
            });
            parent.Add(field);
            _refreshers.Add(() =>
            {
                if (!HasFocus(field))
                {
                    float value = get();
                    if (!Mathf.Approximately(field.value, value))
                    {
                        field.SetValueWithoutNotify(value);
                    }
                }
            });
            return field;
        }

        private static bool HasFocus(VisualElement element)
        {
            return element.panel?.focusController?.focusedElement is VisualElement focused && (focused == element || element.Contains(focused));
        }

        private static string CategoryClass(MapEditorSubcategory category) => "cat-" + category.ToString().ToLowerInvariant();

        /// <summary>A short name for a category's chip; the group heading in the list has the map editor's full label.</summary>
        private static string ShortLabel(MapEditorSubcategory category) => category switch
        {
            MapEditorSubcategory.Tools => "TOOLS",
            MapEditorSubcategory.MaterialsAndParts => "PARTS",
            MapEditorSubcategory.Clothing => "CLOTHES",
            MapEditorSubcategory.Medical => "MEDICAL",
            MapEditorSubcategory.FoodAndDrink => "FOOD",
            MapEditorSubcategory.Devices => "DEVICES",
            MapEditorSubcategory.Weapons => "WEAPONS",
            _ => "MISC",
        };

        private static string HoldName(HoldStyle style) => (HoldAnimation.StateName(style) ?? style.ToString()).ToUpperInvariant();

        // The top bar and the hint ---------------------------------------------------------------------------------------

        private void BuildBar(VisualElement root)
        {
            VisualElement bar = El(root, "ih-plate", "ih-bar");
            Group(bar, "HANDS", column =>
            {
                string[] labels = { HandChoices[0].Label, HandChoices[1].Label, HandChoices[2].Label };
                return Segmented(column, labels, () => Array.FindIndex(HandChoices, choice => choice.Hands == _setup.Hands),
                    index => _setup.Hands = HandChoices[index].Hands, new[] { "ih-seg__item--right", null, "ih-seg__item--left" });
            });
            Group(bar, "EDIT", column =>
            {
                VisualElement seg = Segmented(column, new[] { "R", "L" }, () => _setup.EditsWeapon ? -1 : _setup.EditLeft ? 1 : 0, index => _setup.EditLeft = index == 1,
                    new[] { "ih-seg__item--right", "ih-seg__item--left" });
                _refreshers.Add(() => seg.EnableInClassList("is-locked", _setup.Hands != ViewerHands.Both && _setup.Context == ViewerHoldContext.Carry));
                return seg;
            });
            Group(bar, "TOOL", column =>
            {
                VisualElement seg = Segmented(column, new[] { "MOVE", "TURN" }, () => _setup.GizmoTool == ViewerGizmo.Tool.Move ? 0 : 1,
                    index => _setup.GizmoTool = index == 0 ? ViewerGizmo.Tool.Move : ViewerGizmo.Tool.Rotate, new[] { "ih-hue-move", "ih-hue-turn" });
                _refreshers.Add(() => seg.EnableInClassList("is-locked", _setup.Tab == ViewerHoldTab.Pose));
                return seg;
            });

            // The axes of the gizmo, and of the grip numbers in the panel: the item's own, or the world's.
            Group(bar, "AXES", column => Segmented(column, new[] { "LOCAL", "WORLD" }, () => _setup.GizmoLocal ? 0 : 1, index => _setup.GizmoLocal = index == 0,
                new[] { "ih-hue-local", "ih-hue-world" }));

            // What the camera looks at: the point being edited, the item, or the whole character.
            Group(bar, "FOCUS", column => Segmented(column, new[] { "POINT", "ITEM", "CHAR" }, () => (int)_setup.Focus, index => _setup.Focus = (ViewerHoldFocus)index,
                new[] { "ih-hue-point", "ih-hue-item", "ih-hue-char" }));
            Btn(bar, "FRAME", () => _setup.Frame(), "ih-btn--bar", "ih-hue-frame");
            Label undo = Btn(bar, "UNDO", () => _setup.Undo(), "ih-btn--bar", "ih-hue-undo");
            Label redo = Btn(bar, "REDO", () => _setup.Redo(), "ih-btn--bar", "ih-hue-redo");
            _refreshers.Add(() =>
            {
                undo.EnableInClassList("is-off", !_setup.CanUndo);
                redo.EnableInClassList("is-off", !_setup.CanRedo);
            });
            Label pause = Btn(bar, "PAUSE", () => _setup.Paused = !_setup.Paused, "ih-btn--bar", "ih-btn--toggle", "ih-hue-pause");
            _refreshers.Add(() => pause.EnableInClassList("is-on", _setup.Paused));

            // What the mode does (fire, throw, swing): only there when it has something to do.
            Label action = Btn(bar, string.Empty, () => _setup.DoAction(), "ih-btn--bar", "ih-btn--primary");
            _refreshers.Add(() =>
            {
                string label = _setup.ActionLabel;
                SetShown(action, label != null);
                if (label != null && action.text != label)
                {
                    action.text = label;
                }
            });
        }

        /// <summary>A caption over a control: its own small column, returned.</summary>
        private static VisualElement Group(VisualElement bar, string caption, Func<VisualElement, VisualElement> build)
        {
            VisualElement column = El(bar, "ih-group-col");
            Txt(column, caption, "ih-cap");
            build(column);
            return column;
        }

        // The situation bar: the intent, the mode on top of carrying, the gun's hands, where it aims ------------------------------

        private static readonly string[] ModeNames = { "CARRY", "AIM", "THROW HIGH", "THROW LOW", "POINT" };

        private static readonly (string Label, ViewerAimMode Mode)[] AimChoices =
        {
            ("OFF", ViewerAimMode.Off), ("MOUSE", ViewerAimMode.Mouse), ("SWEEP", ViewerAimMode.Sweep), ("FIXED", ViewerAimMode.Fixed),
        };

        private void BuildScene(VisualElement root)
        {
            VisualElement plate = El(root, "ih-plate", "ih-scene");
            VisualElement row = El(plate, "ih-scene__row");
            Group(row, "INTENT", column => Segmented(column, new[] { "HELP", "HARM" }, () => (int)_setup.Intent,
                index => _setup.Intent = (ViewerHoldIntent)index, new[] { "ih-seg__item--help", "ih-seg__item--harm" }));

            Group(row, "MODE", column =>
            {
                VisualElement seg = Segmented(column, ModeNames, () => (int)_setup.Mode, index => _setup.SetMode((ViewerHoldMode)index),
                    new[] { "ih-hue-carry", "ih-hue-aim", "ih-hue-throw", "ih-hue-throwunder", "ih-hue-point" });
                _refreshers.Add(() =>
                {
                    for (int i = 0; i < seg.childCount; i++)
                    {
                        VisualElement item = seg[i];
                        item.EnableInClassList("is-default", i == (int)_setup.DefaultMode);
                        item.EnableInClassList("is-off", i == (int)ViewerHoldMode.Aim && !_setup.IsGun);
                    }
                });
                return seg;
            });

            VisualElement wield = Group(row, "GUN HANDS", column => Segmented(column, new[] { "AUTO", "ONE", "TWO" }, () => (int)_setup.Wield,
                index => _setup.Wield = (ViewerHoldWield)index));
            _refreshers.Add(() => SetShown(wield, _setup.IsGun));

            Group(row, "AIM AT", column =>
            {
                string[] labels = new string[AimChoices.Length];
                for (int i = 0; i < labels.Length; i++)
                {
                    labels[i] = AimChoices[i].Label;
                }

                return Segmented(column, labels, () => Array.FindIndex(AimChoices, choice => choice.Mode == _setup.AimAt),
                    index => _setup.AimAt = AimChoices[index].Mode, new[] { "ih-hue-aimoff", "ih-hue-mouse", "ih-hue-sweep", "ih-hue-fixed" });
            });

            Label note = Txt(plate, string.Empty, "ih-scene__note");
            _refreshers.Add(() =>
            {
                string text = _setup.GameNote ?? "UNDERLINED IS THE DEFAULT FOR THIS ITEM  ·  PICK ANOTHER TO TRY IT  ·  ENTER DOES THE ACTION";
                if (note.text != text)
                {
                    note.text = text;
                }

                note.EnableInClassList("is-warn", _setup.GameNote != null);
            });
        }

        private void BuildHint(VisualElement root)
        {
            VisualElement hint = El(root, "ih-plate", "ih-hint");
            Label text = Txt(hint, string.Empty, "ih-hint__text");
            _refreshers.Add(() =>
            {
                string line = !_setup.Editing
                    ? "NOTHING TO DRAG IN THIS STATE: THE NOTE ON THE RIGHT SAYS WHY  ·  CTRL+Z UNDOES  ·  PAUSE FREEZES TIME  ·  H HIDES THE PANELS"
                    : _setup.Tab == ViewerHoldTab.Grip
                    ? _setup.MovesWeaponHand
                        ? "DRAG AN ARROW OR RING TO MOVE OR TURN THE WEAPON: ITS HAND FOLLOWS, THE ARM TURNS LAND IN THE AIM HAND POSE  ·  W MOVE  E TURN  X AXES  ·  CTRL+Z UNDO"
                    : _setup.Context == ViewerHoldContext.Combat && _setup.EditsWeapon
                        ? "DRAG AN ARROW OR RING TO MOVE OR TURN THE WEAPON: BOTH HANDS FOLLOW THEIR GRIPS  ·  W MOVE  E TURN  X AXES  ·  CTRL+Z UNDO  CTRL+Y REDO"
                        : _setup.Context == ViewerHoldContext.Combat && (_setup.EditsSecondary || _setup.Placed)
                            ? "DRAG AN ARROW OR RING TO MOVE OR TURN WHERE THIS HAND SNAPS ON THE WEAPON  ·  CTRL+Z UNDO  CTRL+Y REDO"
                            : "DRAG AN ARROW OR RING TO MOVE OR TURN THE ITEM IN THE HAND  ·  W MOVE  E TURN  X AXES  1 2 3 HANDS  ·  CTRL+Z UNDO  CTRL+Y REDO"
                    : _setup.SelectedPart.IsGrip
                        ? "DRAG AN ARROW TO MOVE THE GRIP POINT   ·   CLICK A DOT TO PICK ANOTHER PART"
                        : "DRAG A RING TO TURN THE PART   ·   CLICK A DOT TO PICK ANOTHER PART";
                if (text.text != line)
                {
                    text.text = line;
                }
            });
        }

        // The item browser -------------------------------------------------------------------------------------------------

        private void BuildBrowser(VisualElement root)
        {
            VisualElement plate = El(root, "ih-plate", "ih-browser");
            VisualElement head = El(plate, "ih-head");
            Txt(head, "ITEMS", "ih-title");
            Label count = Txt(head, string.Empty, "ih-count");
            Spacer(head);
            Segmented(head, new[] { "TESTS", "HOLDS" }, () => 1, index =>
            {
                if (index == 0)
                {
                    _setup.Active = false;
                }
            });
            _refreshers.Add(() =>
            {
                string text = $"{_setup.Catalog.Shown.Count}/{_setup.Catalog.Total}";
                if (count.text != text)
                {
                    count.text = text;
                }
            });

            VisualElement search = El(plate, "ih-search");
            _search = new TextField();
            _search.AddToClassList("ih-search__field");
            _search.textEdition.placeholder = "SEARCH";
            _search.RegisterValueChangedCallback(change => _setup.Catalog.Filter = change.newValue);
            _search.RegisterCallback<KeyDownEvent>(key =>
            {
                if (key.keyCode == KeyCode.Return || key.keyCode == KeyCode.KeypadEnter || key.keyCode == KeyCode.Escape)
                {
                    _search.Blur();
                }
            });
            search.Add(_search);
            Btn(search, "×", () =>
            {
                _search.value = string.Empty;
                _setup.Catalog.Filter = string.Empty;
            }, "ih-search__clear");

            _categoryChips = El(plate, "ih-chips");
            ScrollView list = new(ScrollViewMode.Vertical);
            list.AddToClassList("ih-list");
            plate.Add(list);
            _list = list.contentContainer;
            _listScroll = list;
            Txt(plate, "UP DOWN STEP  ·  RIGHT DRAG ORBITS", "ih-foot");
        }

        private ScrollView _listScroll;

        private void RebuildCategories()
        {
            _categoryChips.Clear();
            ViewerHoldCatalog catalog = _setup.Catalog;
            AddCategoryChip(null, "ALL", catalog.Total);
            foreach (MapEditorSubcategory category in catalog.Categories)
            {
                AddCategoryChip(category, ShortLabel(category), catalog.CountIn(category));
            }
        }

        private void AddCategoryChip(MapEditorSubcategory? category, string label, int count)
        {
            VisualElement chip = El(_categoryChips, "ih-chip", category.HasValue ? CategoryClass(category.Value) : "cat-all");
            El(chip, "ih-chip__dot", "ih-tint-bg");
            Txt(chip, label, "ih-chip__label");
            Txt(chip, count.ToString(), "ih-chip__count");
            chip.AddManipulator(new Clickable(() => _setup.Catalog.CategoryFilter = category));
            _dynamic.Add(() => chip.EnableInClassList("is-on", _setup.Catalog.CategoryFilter == category));
        }

        private sealed class RowView
        {
            internal ViewerHoldCatalog.Entry Entry;
            internal VisualElement Element;
            internal VisualElement Dirty;
        }

        private void RebuildList()
        {
            ViewerHoldCatalog catalog = _setup.Catalog;
            _builtFilter = catalog.Filter;
            _builtCategory = catalog.CategoryFilter;
            _builtTotal = catalog.Total;
            _list.Clear();
            _rows.Clear();
            MapEditorSubcategory? last = null;
            foreach (ViewerHoldCatalog.Entry entry in catalog.Shown)
            {
                if (catalog.CategoryFilter == null && last != entry.Category)
                {
                    last = entry.Category;
                    VisualElement header = El(_list, "ih-group", CategoryClass(entry.Category));
                    El(header, "ih-group__bar", "ih-tint-bg");
                    Txt(header, ViewerHoldCatalog.LabelOf(entry.Category).ToUpperInvariant(), "ih-group__label", "ih-tint-text");
                    Txt(header, catalog.CountIn(entry.Category).ToString(), "ih-group__count");
                }

                AddRow(entry);
            }

            if (catalog.Shown.Count == 0)
            {
                Txt(_list, catalog.Total == 0 ? "NO ITEM PREFABS UNDER ASSETS/CONTENT" : "NOTHING MATCHES", "ih-empty");
            }
        }

        private void AddRow(ViewerHoldCatalog.Entry entry)
        {
            VisualElement row = El(_list, "ih-row", CategoryClass(entry.Category));
            El(row, "ih-row__stripe", "ih-tint-bg");
            Txt(row, entry.Name, "ih-row__name");
            if (!string.IsNullOrEmpty(entry.Detail))
            {
                Txt(row, entry.Detail.ToUpperInvariant(), "ih-row__detail");
            }

            VisualElement dirty = El(row, "ih-row__dirty");
            row.AddManipulator(new Clickable(() =>
            {
                _search.Blur();
                _setup.Select(entry.Prefab);
            }));
            RowView view = new() { Entry = entry, Element = row, Dirty = dirty };
            _rows.Add(view);
            _dynamic.Add(() =>
            {
                bool selected = _setup.Edit != null && _setup.Edit.Prefab == entry.Prefab;
                row.EnableInClassList("is-selected", selected);
                dirty.EnableInClassList("is-on", _setup.IsDirty(entry.Prefab));
            });
        }

        private void ScrollToSelected()
        {
            foreach (RowView row in _rows)
            {
                if (_setup.Edit != null && row.Entry.Prefab == _setup.Edit.Prefab)
                {
                    _listScroll.ScrollTo(row.Element);
                    return;
                }
            }
        }
    }
}
