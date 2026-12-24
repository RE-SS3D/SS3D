using System;
using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inputs;
using SS3D.Systems.Tile.MapEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerHoldWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The Item holds panel, in UI Toolkit with the UI bible's editor look (tokens, near-solid plates, caps labels, one colour
    /// per category): the item browser on the left, the editor on the right, the tools along the top. It holds no state of
    /// its own beyond what is typed or scrolled; <see cref="ViewerHoldSetup"/> does, and every frame this follows it.
    /// </summary>
    internal sealed class ViewerHoldView
    {
        private const string StylePath = "Assets/Content/Systems/UI/ItemHolds/ItemHolds.uss";
        private const string PanelSettingsPath = "Assets/Content/Systems/UI/Interactions/RadialInteractionMenu/HudOverlayPanelSettings.asset";

        private static readonly (string Label, ViewerHands Hands)[] HandChoices =
        {
            ("RIGHT", ViewerHands.Right), ("BOTH", ViewerHands.Both), ("LEFT", ViewerHands.Left),
        };

        private readonly ViewerHoldSetup _setup;
        private readonly ProceduralAnimationViewer _viewer;
        private readonly ViewerHoldWidgets _ui = new();
        private readonly List<Action> _refreshers;
        private readonly ViewerHoldEditorPanel _editor;
        private readonly ViewerActionPanels _actionPanels;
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
            _refreshers = _ui.Refreshers;
            // A number's scrub is one undo step of what the mode edits (the Actions mode's clip numbers name their own edit).
            ViewerScrubEdit holds = ViewerScrubEdit.Steps(() => setup.History.Hold(), () => setup.History.Release(), () =>
            {
                bool held = setup.History.TryCancelHold(out ViewerHoldSnapshot before);
                if (before != null)
                {
                    setup.Restore(before);
                }

                return held;
            });
            ViewerScrubEdit seats = ViewerScrubEdit.Steps(() => setup.Seats.History.Hold(), () => setup.Seats.History.Release());
            _ui.ScrubEdits = () => setup.Tab == ViewerHoldTab.Objects ? seats : setup.Mode == ViewerMode.ItemHolds ? holds : null;
            _editor = new ViewerHoldEditorPanel(setup, _ui);
            _actionPanels = new ViewerActionPanels(setup, _ui);
        }

        /// <summary>The panel is showing (H hides it).</summary>
        internal bool Visible => _visible;

        /// <summary>A text field has the keyboard (or a number box let go of it with Enter or Escape this frame or the last), so the viewer's keys wait.</summary>
        internal bool IsTyping
        {
            get
            {
                if (!_visible || _root == null || _root.panel == null)
                {
                    return false;
                }

                if (Time.frameCount - _ui.LeftTextFrame <= 1)
                {
                    return true;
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

            // One part of the panel that throws must not stop the rest following the state (nor the gizmo after the panel).
            // By index: a refresher that builds rows (the seats, once found) adds their refreshers to the list as it runs.
            for (int i = 0; i < _refreshers.Count; i++)
            {
                Refresh(_refreshers[i]);
            }

            for (int i = 0; i < _dynamic.Count; i++)
            {
                Refresh(_dynamic[i]);
            }

            if (_scrollPending)
            {
                _scrollPending = false;
                ScrollToSelected();
            }

            LetGoOfInput();
        }

        /// <summary>
        /// Nothing left behind may keep the keys or the clicks: a text box loses the keyboard to a press anywhere else (a button
        /// does not take it) or when it is hidden, and a pointer capture whose release never came is dropped.
        /// </summary>
        private void LetGoOfInput()
        {
            UnityEngine.InputSystem.Mouse mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse == null || _root.panel == null)
            {
                return;
            }

            if (_root.panel.focusController?.focusedElement is VisualElement focused && IsTextInput(focused)
                && (!IsDisplayed(focused) || (mouse.leftButton.wasPressedThisFrame
                    && !IsTextInput(_root.panel.Pick(InputInterface.ScreenToPanel(_root.panel, mouse.position.ReadValue()))))))
            {
                focused.Blur();
            }

            // Not on the frame of the release: the panel may not have heard it yet.
            if (!mouse.leftButton.isPressed && !mouse.leftButton.wasReleasedThisFrame
                && _root.panel.GetCapturingElement(PointerId.mousePointerId) is { } holder)
            {
                UnityEngine.Debug.LogWarning($"[ViewerHoldView] A press was never released: {holder} let go of the pointer.");
                _root.panel.ReleasePointer(PointerId.mousePointerId);
            }
        }

        private static bool IsDisplayed(VisualElement element)
        {
            for (VisualElement current = element; current != null; current = current.parent)
            {
                if (current.resolvedStyle.display == DisplayStyle.None)
                {
                    return false;
                }
            }

            return true;
        }

        private void Refresh(Action refresh)
        {
            try
            {
                refresh();
            }
            catch (Exception exception)
            {
                _setup.ReportFailure(exception, "The panel");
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
            // A fixed grid, so no plate can run over another: the tools on top; the browser, the view and the inspector across
            // the middle; the situation bar, the timeline and the hint docked at the bottom. Only the plates take the pointer.
            VisualElement top = Region(_root, "ih-top");
            VisualElement middle = Region(_root, "ih-middle");
            VisualElement dock = Region(_root, "ih-dock");
            BuildModes(top);
            Spacer(top);
            BuildBar(top);
            _actionPanels.BuildBar(top);
            Spacer(top);
            BuildBrowser(middle);
            _actionPanels.BuildBrowser(middle);
            Region(middle, "ih-view");
            _editor.Build(middle);
            _actionPanels.BuildInspector(middle);
            BuildScene(dock);
            _actionPanels.BuildTimeline(dock);
            BuildHint(dock);
            InputInterface.RegisterDocument(_document);
        }

        /// <summary>A part of the grid: lays out the plates in it and lets the pointer through to the view everywhere else.</summary>
        private static VisualElement Region(VisualElement parent, string name)
        {
            VisualElement region = El(parent, name);
            region.pickingMode = PickingMode.Ignore;
            return region;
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

        // The top bar and the hint ---------------------------------------------------------------------------------------

        private void BuildBar(VisualElement root)
        {
            VisualElement bar = El(root, "ih-plate", "ih-bar");
            // The tools edit a hold or a seat: the Actions mode has its own on the timeline.
            _refreshers.Add(() => SetShown(bar, !_setup.ActionsMode));
            VisualElement hands = Group(bar, "HANDS", column =>
            {
                string[] labels = { HandChoices[0].Label, HandChoices[1].Label, HandChoices[2].Label };
                return _ui.Segmented(column, labels, () => Array.FindIndex(HandChoices, choice => choice.Hands == _setup.Hands),
                    index => _setup.Hands = HandChoices[index].Hands, new[] { "ih-seg__item--right", null, "ih-seg__item--left" });
            });
            VisualElement editHand = Group(bar, "EDIT", column =>
            {
                VisualElement seg = _ui.Segmented(column, new[] { "R", "L" }, () => _setup.Target.EditsWeapon ? -1 : _setup.EditLeft ? 1 : 0, index => _setup.EditLeft = index == 1,
                    new[] { "ih-seg__item--right", "ih-seg__item--left" });
                _refreshers.Add(() => seg.EnableInClassList("is-locked", _setup.Target.HandLocked));
                return seg;
            });
            Group(bar, "TOOL", column =>
            {
                VisualElement seg = _ui.Segmented(column, new[] { "MOVE", "TURN" }, () => _setup.Gizmos.Tool == ViewerGizmo.Tool.Move ? 0 : 1,
                    index => _setup.Gizmos.Tool = index == 0 ? ViewerGizmo.Tool.Move : ViewerGizmo.Tool.Rotate, new[] { "ih-hue-move", "ih-hue-turn" });
                _refreshers.Add(() => seg.EnableInClassList("is-locked", _setup.Tab == ViewerHoldTab.Pose || (_setup.Tab == ViewerHoldTab.Objects && _setup.Seats.SelectedBone != 0)));
                return seg;
            });

            // The axes of the gizmo, and of the grip numbers in the panel: the item's own, or the world's.
            Group(bar, "AXES", column => _ui.Segmented(column, new[] { "LOCAL", "WORLD" }, () => _setup.Gizmos.Local ? 0 : 1, index => _setup.Gizmos.Local = index == 0,
                new[] { "ih-hue-local", "ih-hue-world" }));

            // What the camera looks at: the point being edited, the item, or the whole character.
            Group(bar, "FOCUS", column => _ui.Segmented(column, new[] { "POINT", "ITEM", "CHAR" }, () => (int)_setup.Framing.Focus, index => _setup.Framing.Focus = (ViewerHoldFocus)index,
                new[] { "ih-hue-point", "ih-hue-item", "ih-hue-char" }));
            Btn(bar, "FRAME", () => _setup.Framing.Frame(), "ih-btn--bar", "ih-hue-frame");

            // Off, the model shows alone: no gizmo, item outline, grip marks or joints (Q does the same).
            Label gizmos = Btn(bar, "GIZMOS", () => _setup.Gizmos.Shown = !_setup.Gizmos.Shown, "ih-btn--bar", "ih-btn--toggle", "ih-hue-gizmos");
            _refreshers.Add(() => gizmos.EnableInClassList("is-on", _setup.Gizmos.Shown));
            Label undo = Btn(bar, "UNDO", () => _setup.Undo(), "ih-btn--bar", "ih-hue-undo");
            Label redo = Btn(bar, "REDO", () => _setup.Redo(), "ih-btn--bar", "ih-hue-redo");
            _refreshers.Add(() =>
            {
                undo.EnableInClassList("is-off", !_setup.CanUndo);
                redo.EnableInClassList("is-off", !_setup.CanRedo);
            });
            Label pause = Btn(bar, "PAUSE", () => _setup.Stage.Paused = !_setup.Stage.Paused, "ih-btn--bar", "ih-btn--toggle", "ih-hue-pause");
            _refreshers.Add(() => pause.EnableInClassList("is-on", _setup.Stage.Paused));

            // Objects mode has no item: the hands and which one is edited, and the item's pause, aren't its.
            _refreshers.Add(() =>
            {
                bool items = !_setup.ObjectsMode;
                SetShown(hands, items);
                SetShown(editHand, items);
                SetShown(pause, items);
            });

            // What the mode does (fire, throw, swing): only there when it has something to do.
            Label action = Btn(bar, string.Empty, () => _setup.Stage.DoAction(), "ih-btn--bar", "ih-btn--primary");
            _refreshers.Add(() =>
            {
                string label = _setup.Stage.ActionLabel;
                SetShown(action, label != null);
                if (label != null && action.text != label)
                {
                    action.text = label;
                }
            });
        }

        /// <summary>The viewer's modes, always in the same place whichever mode shows.</summary>
        private void BuildModes(VisualElement top)
        {
            VisualElement plate = El(top, "ih-plate", "ih-modes");
            Group(plate, "MODE", column =>
            {
                ViewerHoldEditorPanel.ModeSwitch(_ui, _setup, column);
                return column;
            });
        }

        /// <summary>A caption over a control: its own small column, returned.</summary>
        internal static VisualElement Group(VisualElement bar, string caption, Func<VisualElement, VisualElement> build)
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
            _refreshers.Add(() => SetShown(plate, _setup.Mode == ViewerMode.ItemHolds));
            VisualElement row = El(plate, "ih-scene__row");
            Group(row, "INTENT", column => _ui.Segmented(column, new[] { "HELP", "HARM" }, () => (int)_setup.Stage.Intent,
                index => _setup.Stage.Intent = (ViewerHoldIntent)index, new[] { "ih-seg__item--help", "ih-seg__item--harm" }));

            Group(row, "MODE", column =>
            {
                VisualElement seg = _ui.Segmented(column, ModeNames, () => (int)_setup.Stage.Mode, index => _setup.Stage.SetMode((ViewerHoldMode)index),
                    new[] { "ih-hue-carry", "ih-hue-aim", "ih-hue-throw", "ih-hue-throwunder", "ih-hue-point" });
                _refreshers.Add(() =>
                {
                    for (int i = 0; i < seg.childCount; i++)
                    {
                        VisualElement item = seg[i];
                        item.EnableInClassList("is-default", i == (int)_setup.Stage.DefaultMode);
                        item.EnableInClassList("is-off", i == (int)ViewerHoldMode.Aim && !_setup.Target.IsGun);
                    }
                });
                return seg;
            });

            VisualElement wield = Group(row, "GUN HANDS", column => _ui.Segmented(column, new[] { "ONE", "TWO" }, () => (int)_setup.Stage.Wield,
                index => _setup.Stage.PickWield((ViewerHoldWield)index)));
            _refreshers.Add(() => SetShown(wield, _setup.Target.IsGun));

            Group(row, "AIM AT", column =>
            {
                string[] labels = new string[AimChoices.Length];
                for (int i = 0; i < labels.Length; i++)
                {
                    labels[i] = AimChoices[i].Label;
                }

                return _ui.Segmented(column, labels, () => Array.FindIndex(AimChoices, choice => choice.Mode == _setup.Stage.AimAt),
                    index => _setup.Stage.AimAt = AimChoices[index].Mode, new[] { "ih-hue-aimoff", "ih-hue-mouse", "ih-hue-sweep", "ih-hue-fixed" });
            });

            Label note = Txt(plate, string.Empty, "ih-scene__note");
            _refreshers.Add(() =>
            {
                string text = _setup.Stage.GameNote ?? "UNDERLINED IS THE DEFAULT FOR THIS ITEM  ·  PICK ANOTHER TO TRY IT  ·  ENTER DOES THE ACTION";
                if (note.text != text)
                {
                    note.text = text;
                }

                note.EnableInClassList("is-warn", _setup.Stage.GameNote != null);
            });
        }

        private void BuildHint(VisualElement root)
        {
            // Not in the Actions mode: its keys are listed under its actions, and the timeline takes the bottom.
            VisualElement hint = El(root, "ih-plate", "ih-hint");
            Label text = Txt(hint, string.Empty, "ih-hint__text");
            _refreshers.Add(() =>
            {
                SetShown(hint, !_setup.ActionsMode);
                string line = _setup.ActionsMode
                    ? string.Empty
                    : !_setup.Gizmos.Shown
                    ? "GIZMOS HIDDEN: NOTHING CAN BE DRAGGED  ·  Q OR GIZMOS SHOWS THEM  ·  H HIDES THE PANELS"
                    : _setup.Tab == ViewerHoldTab.Objects
                    ? "DRAG A RING TO TURN THE BONE, CLICK A DOT TO PICK ANOTHER  ·  ON THE HIPS W MOVES, E TURNS  ·  CTRL+Z UNDO  CTRL+S SAVE"
                    : !_setup.Target.Editing
                    ? "NOTHING TO DRAG IN THIS STATE: THE NOTE ON THE RIGHT SAYS WHY  ·  CTRL+Z UNDOES  ·  PAUSE FREEZES TIME  ·  H HIDES THE PANELS"
                    : _setup.Tab == ViewerHoldTab.Grip
                    ? _setup.Target.MovesWeaponHand
                        ? "DRAG AN ARROW OR RING TO MOVE OR TURN THE WEAPON: ITS HAND FOLLOWS, THE ARM TURNS LAND IN THE AIM HAND POSE  ·  W MOVE  E TURN  X AXES  ·  CTRL+Z UNDO"
                    : _setup.Target.Context == ViewerHoldContext.Combat && _setup.Target.EditsWeapon
                        ? "DRAG AN ARROW OR RING TO MOVE OR TURN THE WEAPON: BOTH HANDS FOLLOW THEIR GRIPS  ·  W MOVE  E TURN  X AXES  ·  CTRL+Z UNDO  CTRL+Y REDO"
                        : _setup.Target.Context == ViewerHoldContext.Combat && (_setup.Target.EditsSecondary || _setup.Target.Placed)
                            ? "DRAG AN ARROW OR RING TO MOVE OR TURN WHERE THIS HAND SNAPS ON THE WEAPON  ·  CTRL+Z UNDO  CTRL+Y REDO"
                            : "DRAG AN ARROW OR RING TO MOVE OR TURN THE ITEM IN THE HAND  ·  W MOVE  E TURN  X AXES  1 2 3 HANDS  ·  CTRL+Z UNDO  CTRL+Y REDO"
                    : _setup.Poses.SelectedPart.IsGrip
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
            _refreshers.Add(() => SetShown(plate, _setup.Mode == ViewerMode.ItemHolds));
            BuildOutfits(plate);
            VisualElement head = El(plate, "ih-head");
            Txt(head, "ITEMS", "ih-title");
            Label count = Txt(head, string.Empty, "ih-count");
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

        /// <summary>
        /// What the body wears, over the items: none or a job's clothes, to see the hold against sleeves, gloves and armour. Chips
        /// that wrap, so another job adds a chip and never widens a bar.
        /// </summary>
        private void BuildOutfits(VisualElement plate)
        {
            ViewerHoldOutfit outfit = _setup.Outfit;
            if (outfit.Count <= 1)
            {
                return;
            }

            Txt(plate, "OUTFIT", "ih-cap");
            VisualElement chips = El(plate, "ih-chips", "ih-chips--outfit");
            for (int i = 0; i < outfit.Count; i++)
            {
                int index = i;
                VisualElement chip = El(chips, "ih-chip", "cat-all");
                Txt(chip, outfit.LabelOf(i), "ih-chip__label");
                chip.AddManipulator(new Clickable(() => outfit.Pick(index)));
                _refreshers.Add(() => chip.EnableInClassList("is-on", outfit.Index == index));
            }
        }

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
