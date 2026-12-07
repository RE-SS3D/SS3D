#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// SS3D → Inventory → Item Icon Baker: every Item prefab's game icon in one grid (<see cref="ItemIconLibrary"/>,
    /// <see cref="ItemIconThumbnails"/>), and for the focused one a preview as it will bake (<see cref="ItemIconStudio"/>),
    /// its camera (<see cref="ItemIconCameraPanel"/>: view, orbit, zoom and move, saved in the prefab so the game follows),
    /// its icon in the HUD's slots, the look and the export (<see cref="ItemIconSettingsPanel"/>). A UI Toolkit window in
    /// the UI bible's look (<c>ItemIconBaker.uss</c>). Documents/architecture/systems/inventory.md.
    /// </summary>
    /// <remarks>
    /// Renders run from <see cref="EditorApplication.update"/>, never inside a UI event, so the window stays responsive.
    /// Textures live only as long as the window.
    /// </remarks>
    public sealed partial class ItemIconBakerWindow : EditorWindow, IItemIconHost
    {
        [SerializeField] private ItemIconBakerState _state = new();

        [NonSerialized] private ItemIconThumbnails _thumbnails;
        [NonSerialized] private ItemIconLibrary _library;
        [NonSerialized] private ItemIconCameraPanel _camera;
        [NonSerialized] private ItemIconStage _stage;
        [NonSerialized] private ItemIconDraft _draft;
        [NonSerialized] private ItemIconSettingsPanel _settingsPanel;
        [NonSerialized] private ItemIconBakeSettings _settings;
        [NonSerialized] private bool _rescanQueued;
        [NonSerialized] private UnityEngine.Object _seenSelection;

        private VisualElement _root;
        private VisualElement _libraryPlate;
        private Label _count;
        private Label _status;
        private VisualElement _progress;
        private VisualElement _progressFill;
        private Button _bakeMarked;
        private Button _bakeShown;

        [MenuItem("SS3D/Inventory/Item Icon Baker")]
        public static void Open()
        {
            ItemIconBakerWindow window = GetWindow<ItemIconBakerWindow>();
            window.minSize = new Vector2(1000f, 640f);
        }

        public string FocusedPath => _state.FocusedPath;

        public bool WornPreview => _stage != null && _stage.WornPreview;

        public Item Subject => Draft()?.Item;

        public ItemIconBakeSettings Settings
        {
            get => _settings;
            set => _settings = value;
        }

        private ItemIconEntry Focused => _library?.Focused;

        private void OnEnable()
        {
            titleContent = new GUIContent("Item Icon Baker");
            _state ??= new ItemIconBakerState();
            _settings = ItemIconBakerPrefs.Load();
            _thumbnails = new ItemIconThumbnails();
            _thumbnails.Rendered += OnThumbnailRendered;
            _library = new ItemIconLibrary(_state, _thumbnails);
            _library.FocusChanged += OnFocusChanged;
            _library.Changed += () =>
            {
                RefreshCounts();
                RefreshDetail(false);
            };
            _camera = new ItemIconCameraPanel(this, _state);
            _settingsPanel = new ItemIconSettingsPanel(this);
            _stage = new ItemIconStage(this, _state, _camera);
            _stage.Rendered += RefreshInGame;
            EditorApplication.update += Tick;
            EditorApplication.projectChanged += QueueRescan;
        }

        private void OnDisable()
        {
            EditorApplication.update -= Tick;
            EditorApplication.projectChanged -= QueueRescan;
            _thumbnails?.Clear();
            FlushDraft();
            _draft?.Dispose();
            _draft = null;
            _stage?.Dispose();
        }

        public void CreateGUI()
        {
            _root = rootVisualElement;
            _root.Clear();
            StyleSheet sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(ItemIconBakerUi.StyleSheetPath);
            if (sheet == null)
            {
                _root.Add(new Label($"Missing {ItemIconBakerUi.StyleSheetPath}."));
                return;
            }

            _root.styleSheets.Add(sheet);
            VisualElement page = ItemIconBakerUi.Element("icon-baker");
            _root.Add(page);
            page.Add(BuildHeader());
            VisualElement body = ItemIconBakerUi.Element("icon-baker__body");
            page.Add(body);
            _libraryPlate = _library.BuildLibrary();
            _libraryPlate.style.display = _state.HideLibrary ? DisplayStyle.None : DisplayStyle.Flex;
            body.Add(_libraryPlate);
            body.Add(_stage.Build());
            body.Add(BuildDetail());
            page.Add(BuildFooter());

            _library.Rescan();
            _library.FollowProjectSelection();
            RefreshDetail(true);
        }

        // ── Host ─────────────────────────────────────────────────────────────

        public void SetStatus(string text, string tone)
        {
            if (_status == null)
            {
                return;
            }

            _status.text = text;
            foreach (string each in new[] { "ok", "warn", "danger" })
            {
                _status.EnableInClassList("icon-baker__status--" + each, each == tone);
            }
        }

        public void FocusItem(string path, bool scrollTo) => _library.Focus(path, scrollTo);

        /// <summary>A prefab was saved: its grid state and game icons (and its variants') are stale.</summary>
        public void AfterPrefabEdit(string path)
        {
            RefreshSaved(path);
            if (_draft != null && path == _draft.Path && !_draft.Dirty)
            {
                // Saved from outside the working copy (a paste to marked items): start from the saved prefab.
                _draft.Dispose();
                _draft = null;
            }
        }

        private void RefreshSaved(string path)
        {
            HashSet<string> affected = ItemIconCatalog.SelfAndVariants(path, _library.Entries);
            _library.Reread(affected);
            _thumbnails.Invalidate(affected);
            _library.RefreshAllCells();
        }

        public void DraftChanged()
        {
            Draft()?.Touch();
            RefreshDetail(false);
            _stage.Queue(true);
        }

        public void FlushDraft()
        {
            if (_draft == null || !_draft.Dirty)
            {
                return;
            }

            if (_draft.Save(out string error))
            {
                RefreshSaved(_draft.Path);
                SetStatus($"Saved {_draft.Item.name}'s icon camera.", "ok");
            }
            else
            {
                SetStatus(error, "danger");
            }

            RefreshDetail(false);
        }

        public List<ItemIconEntry> Marked() => _library.Marked();

        /// <summary>The focused item's working copy, opened when the focus moved to another item.</summary>
        private ItemIconDraft Draft()
        {
            string path = _state.FocusedPath;
            if (_draft != null && _draft.Path == path)
            {
                return _draft;
            }

            FlushDraft();
            _draft?.Dispose();
            _draft = ItemIconDraft.Open(path);
            return _draft;
        }

        public void SettingsChanged(bool rerenderPreview)
        {
            ItemIconBakerPrefs.Save(_settings);
            RefreshDetail(rerenderPreview);
        }

        public void BakeFocused()
        {
            ItemIconEntry entry = Focused;
            if (entry == null)
            {
                return;
            }

            FlushDraft();
            string report = ItemIconBake.BakeSingle(entry, _settings, WornPreview, out string file);
            SetStatus(report, file == null ? "danger" : "ok");
        }

        // ── Layout ───────────────────────────────────────────────────────────

        private VisualElement BuildHeader()
        {
            VisualElement header = ItemIconBakerUi.Element("icon-baker__header");
            header.AddToClassList("icon-baker__plate");
            header.Add(ItemIconBakerUi.Label("ITEM ICON BAKER", "icon-baker__title"));
            _count = ItemIconBakerUi.Label(string.Empty, "icon-baker__count");
            header.Add(_count);
            Button grid = ItemIconBakerUi.Button("GRID", null, "Show or hide the item grid: hidden, the stage takes its room.");
            grid.clicked += () =>
            {
                _state.HideLibrary = !_state.HideLibrary;
                _libraryPlate.style.display = _state.HideLibrary ? DisplayStyle.None : DisplayStyle.Flex;
                grid.EnableInClassList("icon-baker__segment--on", !_state.HideLibrary);
            };
            grid.EnableInClassList("icon-baker__segment--on", !_state.HideLibrary);
            grid.style.marginLeft = 12;
            header.Add(grid);
            header.Add(ItemIconBakerUi.Element("icon-baker__spacer"));
            header.Add(_library.BuildSearch());
            Button rescan = ItemIconBakerUi.Button("RESCAN", () =>
            {
                _library.Rescan();
                SetStatus($"Found {_library.Entries.Count} items.", null);
            }, "Look for added or removed Item prefabs.");
            rescan.style.marginLeft = 8;
            header.Add(rescan);
            header.Add(ItemIconBakerUi.Button("RE-RENDER", RerenderAll, "Render every icon again (after editing materials or meshes)."));
            return header;
        }

        private VisualElement BuildFooter()
        {
            VisualElement footer = ItemIconBakerUi.Element("icon-baker__footer");
            footer.AddToClassList("icon-baker__plate");
            _status = ItemIconBakerUi.Label(
                "Click an icon to inspect it; Ctrl or Shift + click marks several for a batch bake.", "icon-baker__status");
            footer.Add(_status);
            _progress = ItemIconBakerUi.Element("icon-baker__progress");
            _progressFill = ItemIconBakerUi.Element("icon-baker__progress-fill");
            _progress.Add(_progressFill);
            footer.Add(_progress);
            _bakeMarked = ItemIconBakerUi.Button(string.Empty, () => BakeBatch(_library.Marked()), "Bake the marked items.");
            footer.Add(_bakeMarked);
            _bakeShown = ItemIconBakerUi.Button(string.Empty, () => BakeBatch(new List<ItemIconEntry>(_library.Shown)),
                "Bake every item the tab and search show.", "icon-baker__button--primary");
            footer.Add(_bakeShown);
            RefreshCounts();
            return footer;
        }

        private void RefreshCounts()
        {
            if (_count == null || _bakeMarked == null)
            {
                return;
            }

            int shown = _library.Shown.Count, all = _library.Entries.Count;
            _count.text = shown == all ? $"{all} ITEMS" : $"{shown} OF {all} ITEMS";
            int marked = _library.Marked().Count;
            _bakeMarked.text = $"BAKE MARKED · {marked}";
            _bakeMarked.SetEnabled(marked > 0);
            _bakeShown.text = shown == all ? $"BAKE ALL · {shown}" : $"BAKE SHOWN · {shown}";
            _bakeShown.SetEnabled(shown > 0);
        }

        // ── Updates ──────────────────────────────────────────────────────────

        private void QueueRescan() => _rescanQueued = true;

        private void Tick()
        {
            if (_root == null || _library == null)
            {
                return;
            }

            _stage.Poll();

            if (_rescanQueued)
            {
                _rescanQueued = false;
                _library.Rescan();

                // Something changed on disk (git, another tool, our own save): an unedited working copy re-reads its prefab.
                if (_draft != null && !_draft.Dirty)
                {
                    _draft.Dispose();
                    _draft = null;
                    RefreshDetail(true);
                }
            }

            // Polled, not Selection.selectionChanged: the event can lag while the Editor is in the background.
            if (UnityEditor.Selection.activeObject != _seenSelection)
            {
                _seenSelection = UnityEditor.Selection.activeObject;
                _library.FollowProjectSelection();
            }

            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null
                || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            if (_draft != null && _draft.SaveDue)
            {
                FlushDraft();
                return;
            }

            if (_stage.Due)
            {
                _stage.Render(Subject, Focused?.IsClothing ?? false, _settings);
                return;
            }

            if (_thumbnails.Working)
            {
                _thumbnails.RenderSome();
                RefreshProgress();
            }
        }

        private void OnFocusChanged(string path)
        {
            Draft();
            _stage.Reset();
            RefreshDetail(true);
        }

        private void OnThumbnailRendered(string path)
        {
            _library.RefreshCell(path);
            if (path == _state.FocusedPath)
            {
                RefreshInGame();
            }
        }

        private void RefreshProgress()
        {
            if (_progress == null)
            {
                return;
            }

            bool working = _thumbnails.Working;
            _progress.style.visibility = working ? Visibility.Visible : Visibility.Hidden;
            float done = _thumbnails.Total == 0 ? 1f : _thumbnails.Done / (float)_thumbnails.Total;
            _progressFill.style.width = Length.Percent(done * 100f);
            _progress.tooltip = working ? $"Rendering icons: {_thumbnails.Done} / {_thumbnails.Total}" : null;
        }

        private void RerenderAll()
        {
            _thumbnails.Clear();
            _library.RefreshAllCells();
            _thumbnails.QueueMissing(_library.RenderOrder());
            _stage.Queue();
            SetStatus("Rendering every icon again.", null);
        }

        private void BakeBatch(List<ItemIconEntry> entries)
        {
            if (entries.Count == 0)
            {
                return;
            }

            FlushDraft();
            string report = ItemIconBake.BakeMany(entries, _settings, out List<string> written);
            SetStatus(report, written.Count == 0 ? "danger" : report.Contains("nothing to draw") ? "warn" : "ok");
            Debug.Log("[ItemIconBaker] " + report);
        }
    }
}
#endif
