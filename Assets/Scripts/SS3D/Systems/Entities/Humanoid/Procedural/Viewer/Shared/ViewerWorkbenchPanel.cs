using System;
using System.Collections.Generic;
using SS3D.Systems.Inputs;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The workbench's panel, in UI Toolkit with the UI bible's editor look (tokens, near-solid plates, caps labels, one colour
    /// per category): the mode switch, the hint, and the grid each mode's plates (<see cref="IViewerModePanel"/>) go in. It holds no
    /// state of its own beyond what is typed or scrolled; the modes do, and every frame this follows them.
    /// </summary>
    internal sealed class ViewerWorkbenchPanel
    {
        private const string StylePath = "Assets/Content/Systems/UI/ItemHolds/ItemHolds.uss";
        private const string PanelSettingsPath = "Assets/Content/Systems/UI/Interactions/RadialInteractionMenu/HudOverlayPanelSettings.asset";

        private readonly ViewerWorkbench _bench;
        private readonly ViewerWidgets _ui = new();
        private readonly List<Action> _refreshers;
        private readonly List<(ViewerEditMode Mode, IViewerModePanel Panel)> _panels = new();

        private GameObject _host;
        private UIDocument _document;
        private VisualElement _root;
        private bool _visible;

        internal ViewerWorkbenchPanel(ViewerWorkbench bench)
        {
            _bench = bench;
            _refreshers = _ui.Refreshers;
            // A number's scrub is one undo step of what the mode edits (the Actions mode's clip numbers name their own edit).
            _ui.ScrubEdits = () => bench.Current.ScrubEdit;
            foreach (ViewerEditMode mode in bench.Modes)
            {
                _panels.Add((mode, mode.CreatePanel(_ui)));
            }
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

        /// <summary>The element is a text or number box, or inside one: the box itself is what has the focus.</summary>
        internal static bool IsTextInput(VisualElement element)
        {
            for (VisualElement current = element; current != null; current = current.parent)
            {
                if (current.ClassListContains(TextInputBaseField<string>.ussClassName))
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

        /// <summary>Every frame: everything shown follows the modes' state.</summary>
        internal void Tick()
        {
            if (!_visible || _root == null)
            {
                return;
            }

            // One part of the panel that throws must not stop the rest following the state (nor the gizmo after the panel).
            // By index: a refresher that builds rows (the seats, once found) adds their refreshers to the list as it runs.
            for (int i = 0; i < _refreshers.Count; i++)
            {
                Refresh(_refreshers[i]);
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
                UnityEngine.Debug.LogWarning($"[ViewerWorkbenchPanel] A press was never released: {holder} let go of the pointer.");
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
                _bench.ReportFailure(exception, "The panel");
            }
        }

        private void Build()
        {
            if (_root != null)
            {
                return;
            }

            EnsureEventSystem();
            _host = new GameObject("Workbench panel");
            _host.transform.SetParent(_bench.Viewer.transform, false);
            _document = _host.AddComponent<UIDocument>();
            _document.panelSettings = MakePanelSettings();
            _document.sortingOrder = 300f;
            _root = _document.rootVisualElement;
            _root.AddToClassList("ih-root");
            _root.pickingMode = PickingMode.Ignore;
            StyleSheet sheet = UnityEditor.AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
            if (sheet != null)
            {
                _root.styleSheets.Add(sheet);
            }
            else
            {
                UnityEngine.Debug.LogError($"[ViewerWorkbenchPanel] {StylePath} is missing: the panel draws unstyled.");
            }
            // A fixed grid, so no plate can run over another: the tools on top; the browser, the view and the inspector across
            // the middle; the situation bar, the timeline and the hint docked at the bottom. Only the plates take the pointer.
            VisualElement top = Region(_root, "ih-top");
            VisualElement middle = Region(_root, "ih-middle");
            VisualElement dock = Region(_root, "ih-dock");
            BuildModes(top);
            Spacer(top);
            EachMode(top, panel => panel.BuildBar(top));
            Spacer(top);
            EachMode(middle, panel => panel.BuildBrowser(middle));
            Region(middle, "ih-view");
            EachMode(middle, panel => panel.BuildInspector(middle));
            EachMode(dock, panel => panel.BuildDock(dock));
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
            PanelSettings shared = UnityEditor.AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (shared != null)
            {
                // A copy with the shell's theme, so the text draws, scaled to the Game view instead of to the screen's dpi.
                settings = UnityEngine.Object.Instantiate(shared);
            }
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

        /// <summary>
        /// UI Toolkit takes the pointer from an EventSystem; the viewer's scene has none until now. It does not move the focus with the
        /// keyboard: W, S and the arrows are the viewer's own keys, and Ctrl+S put the keyboard into a number box instead of saving.
        /// </summary>
        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null)
            {
                return;
            }

            GameObject events = new("EventSystem");
            events.AddComponent<EventSystem>().sendNavigationEvents = false;
            events.AddComponent<InputSystemUIInputModule>();
        }

        /// <summary>Each mode builds its plates in <paramref name="region"/>; they show only while it does.</summary>
        private void EachMode(VisualElement region, Action<IViewerModePanel> build)
        {
            foreach ((ViewerEditMode mode, IViewerModePanel panel) in _panels)
            {
                int first = region.childCount;
                build(panel);
                for (int i = first; i < region.childCount; i++)
                {
                    VisualElement plate = region[i];
                    _refreshers.Add(() => SetShown(plate, _bench.Current == mode));
                }
            }
        }

        /// <summary>TESTS and a segment per mode, always in the same place whichever shows.</summary>
        private void BuildModes(VisualElement top)
        {
            List<ViewerMode> modes = new() { ViewerMode.Animation };
            List<string> labels = new() { "TESTS" };
            List<string> hues = new() { null };
            foreach (ViewerEditMode mode in _bench.Modes)
            {
                modes.Add(mode.Kind);
                labels.Add(mode.Label);
                hues.Add(mode.Hue);
            }

            VisualElement plate = El(top, "ih-plate", "ih-modes");
            Group(plate, "MODE", column => _ui.Segmented(column, labels.ToArray(), () => modes.IndexOf(_bench.Mode), index =>
            {
                if (modes[index] != _bench.Mode)
                {
                    _bench.SetMode(modes[index]);
                }
            }, hues.ToArray(), "ih-seg--modes"));
        }

        private void BuildHint(VisualElement root)
        {
            VisualElement hint = El(root, "ih-plate", "ih-hint");
            Label text = Txt(hint, string.Empty, "ih-hint__text");
            _refreshers.Add(() =>
            {
                string line = _bench.Current.Hint;
                SetShown(hint, line != null);
                if (line != null && !_bench.Tools.Shown)
                {
                    line = "GIZMOS HIDDEN: NOTHING CAN BE DRAGGED  ·  Q OR GIZMOS SHOWS THEM  ·  H HIDES THE PANELS";
                }

                if (line != null && text.text != line)
                {
                    text.text = line;
                }
            });
        }
    }
}
