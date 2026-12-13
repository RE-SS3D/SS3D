using System;
using System.Collections.Generic;
using SS3D.Systems.Admin.Inspector;
using SS3D.Systems.Inputs;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.AdminInspector
{
    /// <summary>
    /// The admin inspector panel (UI bible <c>inspect</c>; Documents/architecture/2026-12_admin-inspector.md): a header
    /// with the thing's name and status, the Here chips, three tabs, a scrolling body of sections and a footer line. It
    /// opens by the mouse, drags by its header and stays on screen. A snapshot rebuilds only the sections whose rows
    /// changed, and never one holding the field being typed in. It draws what the server sends and asks nothing itself;
    /// <see cref="AdminInspectorUiSubSystem"/> wires it to the network.
    /// </summary>
    public sealed class AdminInspectorView : IInspectRowHost
    {
        private const float OpenOffset = 18f;
        private const float EdgeMargin = 8f;
        private const float LineSeconds = 3f;
        private const float ConfirmSeconds = 3f;

        private readonly InputTextEntryScope _textEntry = new();
        private readonly List<BuiltSection> _built = new();
        private readonly HashSet<string> _shutComponents = new();
        private readonly Button[] _tabs = new Button[3];

        private VisualElement _root;
        private VisualElement _panel;
        private VisualElement _head;
        private Button _back;
        private VisualElement _badge;
        private Label _name;
        private VisualElement _status;
        private Label _sub;
        private VisualElement _foot;
        private int _footSignature;
        private VisualElement _here;
        private VisualElement _filterRow;
        private TextField _filter;
        private ScrollView _body;
        private Label _line;
        private float _lineUntil;
        private Button _confirming;
        private string _confirmingText;
        private float _confirmUntil;
        private TextField _focusedField;
        private bool _dragging;
        private Vector2 _dragPointer;
        private Vector2 _dragStart;
        private bool _placed;

        private InspectTarget _shownTarget;
        private InspectTab _shownTab;
        private bool _hasShown;
        private int _fieldCount;
        private int _logCount;

        public event Action CloseRequested;
        public event Action BackRequested;
        public event Action<InspectTab> TabRequested;
        public event Action<InspectTarget> TargetRequested;
        public event Action<string, InspectValue> EditRequested;
        public event Action<int> UndoRequested;

        /// <summary>The filter or a component's fold changed: the host redraws the last snapshot.</summary>
        public event Action FilterChanged;

        public bool IsAttached => _root != null;

        public bool IsShown => _panel != null && _panel.style.display == DisplayStyle.Flex;

        /// <summary>A field in the panel has focus: typing goes there, and Escape leaves the field first.</summary>
        public bool FieldFocused => _focusedField != null;

        /// <summary>The frame Escape last left a field; that press must not also close the panel.</summary>
        public int EscapeBlurFrame { get; private set; } = -1;

        /// <summary>The tab the panel shows (or asked for).</summary>
        public InspectTab Tab { get; private set; }

        /// <summary>The panel, for automation and layout checks.</summary>
        public VisualElement Panel => _panel;

        /// <summary>The footer's words, for automation.</summary>
        public string LineText => _line != null && _line.style.display == DisplayStyle.Flex ? _line.text : null;

        public void Attach(VisualElement layer, AdminInspectorAssetCatalog catalog)
        {
            if (_root != null)
            {
                return;
            }

            _root = new VisualElement { name = "admin-inspector", pickingMode = PickingMode.Ignore };
            _root.AddToClassList("insp-layer");
            if (catalog != null)
            {
                _root.styleSheets.Add(catalog.UiTokens);
                _root.styleSheets.Add(catalog.UiControls);
                _root.styleSheets.Add(catalog.Style);
            }

            BuildPanel();
            _root.Add(_panel);
            layer.Add(_root);
            SetShown(false);
        }

        public void Detach()
        {
            Blur();
            _textEntry.Exit();
            _root?.RemoveFromHierarchy();
            _root = null;
            _panel = null;
            _built.Clear();
        }

        /// <summary>Opens at the mouse (bottom-left screen pixels) with a placeholder header until the snapshot comes.</summary>
        public void OpenAt(Vector2 screenPosition, string name, string icon)
        {
            ClearBody();
            _hasShown = false;
            _fieldCount = 0;
            _logCount = 0;
            Tab = InspectTab.Overview;
            _filter.SetValueWithoutNotify(string.Empty);
            SetHeader(name, "Asking the server…", icon, null, null, null, null);
            SetFoot(Array.Empty<InspectRow>());
            UpdateTabs();
            HideLine();
            SetShown(true);
            PlaceNear(screenPosition);
        }

        /// <summary>Moves the panel to another target (a link, a chip, back) without moving it on screen.</summary>
        public void Retarget(string name, string icon)
        {
            ClearBody();
            _hasShown = false;
            _fieldCount = 0;
            _logCount = 0;
            Tab = InspectTab.Overview;
            SetHeader(name, "Asking the server…", icon, null, null, null, null);
            SetFoot(Array.Empty<InspectRow>());
            UpdateTabs();
            HideLine();
        }

        public void Hide()
        {
            Blur();
            CancelConfirm();
            SetShown(false);
            ClearBody();
        }

        /// <summary>The Here row: <paramref name="chips"/> with <paramref name="current"/> lit; hidden with one chip or none.</summary>
        public void SetHere(IReadOnlyList<HereChip> chips, InspectTarget current)
        {
            _here.Clear();
            bool show = chips != null && chips.Count > 1;
            _here.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show)
            {
                return;
            }

            _here.Add(Ui.Text("Here", "insp__herelabel"));
            foreach (HereChip chip in chips)
            {
                InspectTarget target = chip.Target;
                Button button = new(() => TargetRequested?.Invoke(target)) { name = "insp-here-" + target.LogKey, text = string.Empty };
                button.AddToClassList("insp-chip");
                button.EnableInClassList("insp-chip--on", target.Equals(current));
                button.Add(Ui.Icon("insp-chip__icon", Ui.IconClass(chip.Icon)));
                button.Add(Ui.Text(chip.Name, "insp-chip__text"));
                _here.Add(button);
            }
        }

        public void SetCanGoBack(bool canGoBack) => _back.style.display = canGoBack ? DisplayStyle.Flex : DisplayStyle.None;

        /// <summary>
        /// Makes the next <see cref="Render"/> rebuild every section. A refused edit sends no new snapshot, so without
        /// this a flipped switch or a typed number would keep showing a value the server never took.
        /// </summary>
        public void ForgetBuilt()
        {
            for (int i = 0; i < _built.Count; i++)
            {
                _built[i] = new BuiltSection(int.MinValue, _built[i].Element);
            }
        }

        /// <summary>Draws a snapshot. Same target and tab: only changed sections rebuild.</summary>
        public void Render(InspectSnapshot snapshot)
        {
            if (_panel == null)
            {
                return;
            }

            bool fresh = !_hasShown || !snapshot.Target.Equals(_shownTarget) || snapshot.Tab != _shownTab;
            if (fresh)
            {
                ClearBody();
                _body.scrollOffset = Vector2.zero;
            }

            _hasShown = true;
            _shownTarget = snapshot.Target;
            _shownTab = snapshot.Tab;
            Tab = snapshot.Tab;
            if (snapshot.Tab == InspectTab.Fields)
            {
                _fieldCount = snapshot.FieldCount;
            }

            _logCount = snapshot.LogCount;
            SetHeader(snapshot.Name, snapshot.Subtitle, snapshot.Icon, snapshot.Category, snapshot.Status, snapshot.StatusTone, snapshot.StatusIcon);
            SetFoot(snapshot.Foot ?? Array.Empty<InspectRow>());
            UpdateTabs();
            _filterRow.style.display = snapshot.Tab == InspectTab.Fields ? DisplayStyle.Flex : DisplayStyle.None;
            _panel.EnableInClassList("insp--gone", false);

            if (snapshot.Tab == InspectTab.Log)
            {
                RenderLog(snapshot.Log ?? Array.Empty<InspectLogLine>());
            }
            else
            {
                RenderSections(snapshot.Sections ?? Array.Empty<InspectSection>(), snapshot.Tab == InspectTab.Fields);
            }
        }

        /// <summary>The target went (despawned, or the session ended): the body empties and the footer says why.</summary>
        public void ShowGone(string reason)
        {
            Blur();
            ClearBody();
            _hasShown = false;
            _panel.EnableInClassList("insp--gone", true);
            _sub.text = reason;
            SetFoot(Array.Empty<InspectRow>());
            ShowLine(reason, true);
            _lineUntil = float.MaxValue;
        }

        /// <summary>A short line in the footer: a refusal or an action's result.</summary>
        public void ShowLine(string text, bool warn)
        {
            if (_line == null || string.IsNullOrEmpty(text))
            {
                return;
            }

            _line.text = text;
            _line.EnableInClassList("insp__line--warn", warn);
            _line.style.display = DisplayStyle.Flex;
            _lineUntil = Time.unscaledTime + LineSeconds;
        }

        /// <summary>Call every frame: times out the footer line and a Danger button's second ask.</summary>
        public void Tick()
        {
            float now = Time.unscaledTime;
            if (_line != null && _line.style.display == DisplayStyle.Flex && now >= _lineUntil)
            {
                HideLine();
            }

            if (_confirming != null && now >= _confirmUntil)
            {
                CancelConfirm();
            }
        }

        /// <summary>Leaves the focused field; true when one had focus.</summary>
        public bool Blur()
        {
            if (_focusedField == null)
            {
                return false;
            }

            TextField field = _focusedField;
            _focusedField = null;
            field.Blur();
            _textEntry.Exit();
            return true;
        }

        // ---- IInspectRowHost ----

        void IInspectRowHost.Edit(string key, InspectValue value) => EditRequested?.Invoke(key, value);

        void IInspectRowHost.Undo(int entryId) => UndoRequested?.Invoke(entryId);

        void IInspectRowHost.Inspect(InspectTarget target) => TargetRequested?.Invoke(target);

        void IInspectRowHost.ShowLine(string text, bool warn) => ShowLine(text, warn);

        void IInspectRowHost.FieldFocus(TextField field, bool focused)
        {
            if (focused)
            {
                _focusedField = field;
                _textEntry.Enter();
            }
            else if (_focusedField == field)
            {
                _focusedField = null;
                _textEntry.Exit();
            }
        }

        void IInspectRowHost.FieldEscaped() => EscapeBlurFrame = Time.frameCount;

        bool IInspectRowHost.ConfirmDanger(Button button, InspectRow row)
        {
            if (_confirming == button && Time.unscaledTime < _confirmUntil)
            {
                CancelConfirm();
                return true;
            }

            CancelConfirm();
            Label words = Ui.ButtonText(button);
            _confirming = button;
            _confirmingText = words != null ? words.text : row.Label;
            _confirmUntil = Time.unscaledTime + ConfirmSeconds;
            if (words != null)
            {
                words.text = row.Label + "? Click again";
            }

            button.AddToClassList("insp-btn--arming");
            return false;
        }

        // ---- Building ----

        private void BuildPanel()
        {
            _panel = new VisualElement { name = "admin-inspector-panel", pickingMode = PickingMode.Position };
            _panel.AddToClassList("insp");
            _panel.AddToClassList(UiSelect.ListHostClassName);

            _head = Ui.Row("insp__head");
            _head.pickingMode = PickingMode.Position;
            _back = Ui.IconButton("insp__back", "insp-icon--back", () => BackRequested?.Invoke());
            _back.name = "insp-back";
            _back.style.display = DisplayStyle.None;
            _head.Add(_back);
            _badge = Ui.Box("insp__badge");
            _badge.Add(Ui.Icon("insp__badge-icon", "insp-icon--cube"));
            _head.Add(_badge);
            VisualElement titles = Ui.Box("insp__titles");
            VisualElement nameRow = Ui.Row("insp__namerow");
            _name = Ui.Text(string.Empty, "insp__name");
            _name.name = "insp-name";
            nameRow.Add(_name);
            titles.Add(nameRow);
            _sub = Ui.Text(string.Empty, "insp__sub");
            titles.Add(_sub);
            _head.Add(titles);
            _status = Ui.Box("insp__status");
            _status.name = "insp-status";
            _head.Add(_status);
            Button close = Ui.IconButton("insp__close", "insp-icon--x", () => CloseRequested?.Invoke());
            close.name = "insp-close";
            _head.Add(close);
            _head.RegisterCallback<PointerDownEvent>(OnHeadDown);
            _head.RegisterCallback<PointerMoveEvent>(OnHeadMove);
            _head.RegisterCallback<PointerUpEvent>(OnHeadUp);
            _head.RegisterCallback<PointerCaptureOutEvent>(_ => _dragging = false);
            _panel.Add(_head);

            _here = Ui.Row("insp__here");
            _here.style.display = DisplayStyle.None;
            _panel.Add(_here);

            VisualElement tabs = Ui.Row("insp__tabs");
            AddTab(tabs, InspectTab.Overview);
            AddTab(tabs, InspectTab.Fields);
            AddTab(tabs, InspectTab.Log);
            _panel.Add(tabs);

            _filterRow = Ui.Row("insp__filter");
            _filterRow.pickingMode = PickingMode.Position;
            _filterRow.Add(Ui.Icon("insp__filter-icon", "insp-icon--search"));
            _filter = new TextField { name = "insp-filter" };
            _filter.AddToClassList("insp-field");
            _filter.AddToClassList("insp__filter-field");
            _filter.textEdition.placeholder = "Filter fields";
            _filter.RegisterCallback<FocusInEvent>(_ =>
            {
                _filterRow.AddToClassList("insp-val--focus");
                ((IInspectRowHost)this).FieldFocus(_filter, true);
            });
            _filter.RegisterCallback<FocusOutEvent>(_ =>
            {
                _filterRow.RemoveFromClassList("insp-val--focus");
                ((IInspectRowHost)this).FieldFocus(_filter, false);
            });
            _filter.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Escape)
                {
                    return;
                }

                Blur();
                EscapeBlurFrame = Time.frameCount;
                e.StopPropagation();
            }, TrickleDown.TrickleDown);
            _filter.RegisterValueChangedCallback(_ =>
            {
                // A new filter redraws every component; the next snapshot keeps it.
                ClearBody();
                _hasShown = false;
                FilterChanged?.Invoke();
            });
            _filterRow.Add(_filter);
            VisualElement legend = Ui.Row("insp__legend");
            VisualElement syncedIcon = Ui.Icon("insp-row__where", "insp-icon--refresh");
            syncedIcon.AddToClassList("insp-row__where--sync");
            legend.Add(syncedIcon);
            legend.Add(Ui.Text("synced", "insp__legend-text"));
            legend.Add(Ui.Icon("insp-row__where", "insp-icon--chip"));
            legend.Add(Ui.Text("server", "insp__legend-text"));
            _filterRow.Add(legend);
            _filterRow.style.display = DisplayStyle.None;
            _panel.Add(_filterRow);

            _body = new ScrollView(ScrollViewMode.Vertical) { name = "insp-body" };
            _body.AddToClassList("insp__body");
            _panel.Add(_body);

            _line = Ui.Text(string.Empty, "insp__line");
            _line.name = "insp-line";
            _line.style.display = DisplayStyle.None;
            _panel.Add(_line);

            _foot = Ui.Row("insp__foot");
            _foot.name = "insp-foot";
            _foot.pickingMode = PickingMode.Position;
            _panel.Add(_foot);

            _panel.RegisterCallback<GeometryChangedEvent>(_ => KeepOnScreen());
        }

        private void AddTab(VisualElement tabs, InspectTab tab)
        {
            Button button = new(() =>
            {
                if (Tab == tab)
                {
                    return;
                }

                Tab = tab;
                UpdateTabs();
                TabRequested?.Invoke(tab);
            }) { name = "insp-tab-" + tab.ToString().ToLowerInvariant(), text = string.Empty };
            button.AddToClassList("insp-tab");
            button.Add(Ui.Text(string.Empty, "insp-tab__text"));
            tabs.Add(button);
            _tabs[(int)tab] = button;
        }

        private void UpdateTabs()
        {
            TabText(0).text = "Overview";
            TabText(1).text = _fieldCount > 0 ? $"All fields {_fieldCount}" : "All fields";
            TabText(2).text = _logCount > 0 ? $"Log {_logCount}" : "Log";
            for (int i = 0; i < _tabs.Length; i++)
            {
                _tabs[i].EnableInClassList("insp-tab--on", i == (int)Tab);
            }
        }

        /// <summary>The words of tab <paramref name="index"/>.</summary>
        private Label TabText(int index) => _tabs[index].Q<Label>(className: "insp-tab__text");

        private void SetHeader(string name, string subtitle, string icon, string category, string status, string tone, string statusIcon)
        {
            _name.text = string.IsNullOrEmpty(name) ? "It" : name;
            _sub.text = subtitle ?? string.Empty;
            _badge.ClearClassList();
            _badge.AddToClassList("insp__badge");
            _badge.AddToClassList(InspectPanelParts.CategoryClass(category));
            VisualElement badgeIcon = _badge[0];
            badgeIcon.ClearClassList();
            badgeIcon.AddToClassList("insp__badge-icon");
            badgeIcon.AddToClassList("insp-icon");
            badgeIcon.AddToClassList(Ui.IconClass(icon));
            _status.Clear();
            _status.style.display = string.IsNullOrEmpty(status) ? DisplayStyle.None : DisplayStyle.Flex;
            if (!string.IsNullOrEmpty(status))
            {
                VisualElement tag = Ui.Tag(statusIcon, status, tone);
                tag.name = "insp-status-tag";
                _status.Add(tag);
            }
        }

        /// <summary>The footer's buttons, rebuilt only when they change and not while one of them asks to confirm.</summary>
        private void SetFoot(InspectRow[] rows)
        {
            int signature = InspectPanelParts.FootSignature(rows);
            bool same = signature == _footSignature && _foot.childCount > 0;
            bool asking = _confirming != null && _foot.Contains(_confirming);
            if (same || asking)
            {
                return;
            }

            _footSignature = signature;
            InspectPanelParts.FillFoot(_foot, rows, this);
        }

        private void RenderSections(InspectSection[] sections, bool fieldsTab)
        {
            string filter = fieldsTab ? _filter.value?.Trim() : null;
            if (sections.Length == 0)
            {
                ReplaceAll(InspectPanelParts.Empty(fieldsTab ? "No fields to show" : "Nothing to show"), 1);
                return;
            }

            for (int i = 0; i < sections.Length; i++)
            {
                int signature = InspectPanelParts.Signature(sections[i], filter, fieldsTab && _shutComponents.Contains(sections[i].Title));
                if (i < _built.Count && (_built[i].Signature == signature || Holding(_built[i].Element)))
                {
                    continue;
                }

                VisualElement element = fieldsTab ? BuildComponent(sections[i], filter) : BuildSection(sections[i]);
                SetBuilt(i, signature, element);
            }

            TrimBuilt(sections.Length);
        }

        private VisualElement BuildSection(InspectSection section)
        {
            VisualElement outer = Ui.Box("insp-section");
            outer.name = "insp-section-" + section.Title;
            outer.AddToClassList(InspectPanelParts.CategoryClass(section.Category));
            VisualElement head = Ui.Row("insp-section__head");
            head.Add(Ui.Icon("insp-section__icon", Ui.IconClass(section.Icon)));
            head.Add(Ui.Text(section.Title, "insp-section__title"));
            outer.Add(head);
            VisualElement box = Ui.Box("insp-section__content");
            outer.Add(box);
            VisualElement group = null;
            foreach (InspectRow row in section.Rows ?? Array.Empty<InspectRow>())
            {
                // Consecutive actions share one row of buttons, consecutive cells one grid.
                string groupClass = InspectRowRenderer.GroupClass(row.Type);
                if (groupClass != null)
                {
                    if (group == null || !group.ClassListContains(groupClass))
                    {
                        group = Ui.Row(groupClass);
                        box.Add(group);
                    }

                    group.Add(InspectRowRenderer.Build(row, this, false));
                    continue;
                }

                group = null;
                box.Add(InspectRowRenderer.Build(row, this, false));
            }

            InspectPanelParts.AddOmitted(box, section.Omitted);
            return outer;
        }

        private VisualElement BuildComponent(InspectSection section, string filter)
        {
            bool filtering = !string.IsNullOrEmpty(filter);
            bool shut = !filtering && _shutComponents.Contains(section.Title);
            VisualElement box = Ui.Box("insp-comp");
            box.name = "insp-comp-" + section.Title;
            box.EnableInClassList("insp-comp--shut", shut);
            InspectRow[] rows = section.Rows ?? Array.Empty<InspectRow>();
            int shown = 0;
            VisualElement list = Ui.Box("insp-comp__rows");
            foreach (InspectRow row in rows)
            {
                if (filtering && row.Label.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                list.Add(InspectRowRenderer.Build(row, this, true));
                shown++;
            }

            if (filtering && shown == 0)
            {
                box.style.display = DisplayStyle.None;
            }

            Button head = new(() => ToggleComponent(section.Title)) { text = string.Empty };
            head.AddToClassList("insp-comp__head");
            head.Add(Ui.Icon("insp-comp__chev", "insp-icon--chevron"));
            head.Add(Ui.Text(section.Title, "insp-comp__name"));
            head.Add(Ui.Box("insp-row__fill"));
            head.Add(Ui.Text(filtering ? $"{shown} of {rows.Length} fields" : $"{rows.Length} fields", "insp-comp__n"));
            box.Add(head);
            if (!shut)
            {
                box.Add(list);
                InspectPanelParts.AddOmitted(list, section.Omitted);
            }

            return box;
        }

        private void ToggleComponent(string title)
        {
            if (!_shutComponents.Remove(title))
            {
                _shutComponents.Add(title);
            }

            // Redraw now from what is on screen: the next snapshot may not change anything.
            FilterChanged?.Invoke();
        }

        private void RenderLog(InspectLogLine[] lines)
        {
            int signature = InspectPanelParts.LogSignature(lines);
            if (_built.Count == 1 && _built[0].Signature == signature)
            {
                return;
            }

            ReplaceAll(InspectPanelParts.Log(lines, id => UndoRequested?.Invoke(id)), signature);
        }

        /// <summary>A section the admin is using right now (a focused field, an open list, a Danger button asking) stays.</summary>
        private bool Holding(VisualElement element)
        {
            if (_focusedField != null && element.Contains(_focusedField))
            {
                return true;
            }

            if (_confirming != null && element.Contains(_confirming))
            {
                return true;
            }

            bool open = false;
            element.Query<UiSelect>().ForEach(select => open |= select.IsOpen);
            return open;
        }

        private void SetBuilt(int index, int signature, VisualElement element)
        {
            if (index < _built.Count)
            {
                int at = _body.contentContainer.IndexOf(_built[index].Element);
                _built[index].Element.RemoveFromHierarchy();
                _body.contentContainer.Insert(Mathf.Max(0, at), element);
                _built[index] = new BuiltSection(signature, element);
                return;
            }

            _body.Add(element);
            _built.Add(new BuiltSection(signature, element));
        }

        private void TrimBuilt(int count)
        {
            while (_built.Count > count)
            {
                _built[^1].Element.RemoveFromHierarchy();
                _built.RemoveAt(_built.Count - 1);
            }
        }

        private void ReplaceAll(VisualElement element, int signature)
        {
            if (_built.Count == 1 && Holding(_built[0].Element))
            {
                return;
            }

            ClearBody();
            SetBuilt(0, signature, element);
        }

        private void ClearBody()
        {
            if (_focusedField != null && _body != null && _body.Contains(_focusedField))
            {
                Blur();
            }

            CancelConfirm();
            _body?.Clear();
            _built.Clear();
        }

        private void CancelConfirm()
        {
            if (_confirming != null)
            {
                Label words = Ui.ButtonText(_confirming);
                if (words != null)
                {
                    words.text = _confirmingText;
                }

                _confirming.RemoveFromClassList("insp-btn--arming");
            }

            _confirming = null;
        }

        private void HideLine()
        {
            if (_line != null)
            {
                _line.style.display = DisplayStyle.None;
            }
        }

        private void SetShown(bool shown)
        {
            if (_panel != null)
            {
                _panel.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        // ---- Placement and drag ----

        private void PlaceNear(Vector2 screenPosition)
        {
            Vector2 at = screenPosition;
            if (_panel.panel != null)
            {
                at = InputInterface.ScreenToPanel(_panel.panel, screenPosition);
            }

            _panel.style.left = at.x + OpenOffset;
            _panel.style.top = at.y + OpenOffset;
            _placed = true;
            KeepOnScreen();
        }

        /// <summary>Pulls the panel back inside its layer: opened near an edge, or the layer shrank.</summary>
        private void KeepOnScreen()
        {
            if (!_placed || _root == null || _panel.style.display == DisplayStyle.None)
            {
                return;
            }

            float width = _panel.resolvedStyle.width;
            float height = _panel.resolvedStyle.height;
            float layerWidth = _root.resolvedStyle.width;
            float layerHeight = _root.resolvedStyle.height;
            if (float.IsNaN(width) || float.IsNaN(height) || float.IsNaN(layerWidth) || float.IsNaN(layerHeight) || layerWidth <= 0f)
            {
                return;
            }

            float left = _panel.style.left.value.value;
            float top = _panel.style.top.value.value;
            float clampedLeft = Mathf.Clamp(left, EdgeMargin, Mathf.Max(EdgeMargin, layerWidth - width - EdgeMargin));
            float clampedTop = Mathf.Clamp(top, EdgeMargin, Mathf.Max(EdgeMargin, layerHeight - height - EdgeMargin));
            if (!Mathf.Approximately(left, clampedLeft))
            {
                _panel.style.left = clampedLeft;
            }

            if (!Mathf.Approximately(top, clampedTop))
            {
                _panel.style.top = clampedTop;
            }
        }

        private void OnHeadDown(PointerDownEvent evt)
        {
            if (evt.button != 0 || IsInsideButton(evt.target as VisualElement))
            {
                return;
            }

            _dragging = true;
            _dragPointer = evt.position;
            _dragStart = new Vector2(_panel.style.left.value.value, _panel.style.top.value.value);
            _head.CapturePointer(evt.pointerId);
            evt.StopPropagation();
        }

        private void OnHeadMove(PointerMoveEvent evt)
        {
            if (!_dragging)
            {
                return;
            }

            Vector2 to = _dragStart + ((Vector2)evt.position - _dragPointer);
            _panel.style.left = to.x;
            _panel.style.top = to.y;
            KeepOnScreen();
            evt.StopPropagation();
        }

        private void OnHeadUp(PointerUpEvent evt)
        {
            if (!_dragging)
            {
                return;
            }

            _dragging = false;
            _head.ReleasePointer(evt.pointerId);
            evt.StopPropagation();
        }

        private bool IsInsideButton(VisualElement element)
        {
            for (VisualElement e = element; e != null && e != _head; e = e.parent)
            {
                if (e is Button)
                {
                    return true;
                }
            }

            return false;
        }

        private readonly struct BuiltSection
        {
            public BuiltSection(int signature, VisualElement element)
            {
                Signature = signature;
                Element = element;
            }

            public int Signature { get; }
            public VisualElement Element { get; }
        }
    }
}
