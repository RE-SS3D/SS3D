#if UNITY_EDITOR
using System;
using System.Threading.Tasks;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// The Item Icon Baker's stage: the focused item's icon as large as the window allows, in the bake's look, on a
    /// choice of backdrops, with guides (centre, fit margin, silhouette box). Drag it to move the item, scroll to zoom
    /// (both snap; written through <see cref="ItemIconCameraPanel"/>). It renders at the stage's own pixel size, keeping
    /// lines in proportion to the bake; BAKE PX shows the bake's real pixels instead, enlarged without smoothing.
    /// </summary>
    internal sealed class ItemIconStage
    {
        private const int CheckerSize = 512;
        private const int MinRender = 256;
        private const int MaxRender = 1024;
        private const long ZoomCommitDelayMs = 350;

        /// <summary>Right after an edit the preview renders at most this wide, then full size once edits pause.</summary>
        private const int QuickRender = 512;
        private const double RefineDelay = 0.4;

        private static readonly string[] Backdrops = { "CHECKER", "HUD", "BLACK", "LIGHT" };
        private static readonly string[] Modes = { "SHARP", "BAKE PX" };

        private readonly IItemIconHost _host;
        private readonly ItemIconBakerState _state;
        private readonly ItemIconCameraPanel _camera;

        private Texture2D _preview;
        private Texture2D _checker;
        private bool _failed;
        private int _renderSize = MinRender;
        private bool _quick;
        private int _generation;
        private Task<Color32[]> _composing;
        private int _composingGeneration;
        private int _composingSize;
        private bool _composingPixels;
        private bool _needsRefine;
        private double _refineAt;

        // Drag and wheel: shown at once on the image, written to the prefab on release or after a pause.
        private bool _dragging;
        private Vector2 _dragStart;
        private Vector2 _dragOffset;
        private float _pendingZoom = -1f;
        private Vector2 _zoomAnchor;

        // The live transform of a saved drag or zoom, held on the old picture until the new render replaces it, so the
        // panel's rebuild in between doesn't snap the item back.
        private bool _holding;
        private StyleTranslate _heldTranslate;
        private StyleScale _heldScale;
        private StyleTransformOrigin _heldOrigin;
        private IVisualElementScheduledItem _zoomCommit;

        private VisualElement _header;
        private VisualElement _area;
        private VisualElement _toolbar;
        private VisualElement _frame;
        private VisualElement _viewport;
        private VisualElement _image;
        private VisualElement _silhouetteBox;
        private Label _note;

        public ItemIconStage(IItemIconHost host, ItemIconBakerState state, ItemIconCameraPanel camera)
        {
            _host = host;
            _state = state;
            _camera = camera;
        }

        /// <summary>The preview changed (the window refreshes what shows it elsewhere).</summary>
        public event Action Rendered;

        public bool WornPreview { get; private set; }

        public bool Queued { get; private set; }

        /// <summary>A render is waiting: one queued, or the full-size pass after a quick one.</summary>
        public bool Due => Queued || (_needsRefine && EditorApplication.timeSinceStartup >= _refineAt);

        /// <summary>The last preview, for the worn form's slot images. Owned here.</summary>
        public Texture2D Preview => _preview;

        public VisualElement Build()
        {
            VisualElement plate = ItemIconBakerUi.Element("icon-baker__stage");
            plate.AddToClassList("icon-baker__plate");
            _header = ItemIconBakerUi.Element("icon-baker__stage-header");
            _area = ItemIconBakerUi.Element("icon-baker__stage-area");
            _area.RegisterCallback<GeometryChangedEvent>(_ => Resize());
            _toolbar = ItemIconBakerUi.Element("icon-baker__stage-toolbar");
            plate.Add(_header);
            plate.Add(_area);
            plate.Add(_toolbar);
            return plate;
        }

        /// <summary>Rebuilds the stage for <paramref name="entry"/> (null: nothing focused). Keeps the current preview.</summary>
        public void Show(ItemIconEntry entry)
        {
            _header.Clear();
            _area.Clear();
            _toolbar.Clear();
            _silhouetteBox = null;
            _image = null;
            if (entry == null)
            {
                _area.Add(ItemIconBakerUi.Label("Pick an item in the grid.", "icon-baker__empty"));
                return;
            }

            BuildHeader(entry);
            BuildViewport();
            BuildToolbar(entry);
            Resize();
            SetImage(_preview);
        }

        /// <summary>A new item is focused: the old preview and form no longer apply.</summary>
        public void Reset()
        {
            _generation++;
            _composing = null;
            _holding = false;
            WornPreview = false;
            DestroyPreview();
        }

        /// <summary>Asks for a render; <paramref name="quick"/> (after an edit) renders small first and full size after a pause.</summary>
        public void Queue(bool quick = false)
        {
            Queued = true;
            _quick |= quick;
            if (quick)
            {
                _refineAt = EditorApplication.timeSinceStartup + RefineDelay;
            }

            if (_note != null && _preview == null)
            {
                _note.text = "RENDERING…";
            }
        }

        /// <summary>Renders the due preview of <paramref name="subject"/> (the working copy) with <paramref name="settings"/>.</summary>
        public void Render(Item subject, bool clothing, ItemIconBakeSettings settings)
        {
            bool quick = Queued && _quick && !_state.PixelPreview && _renderSize > QuickRender;
            Queued = false;
            _quick = false;
            _needsRefine = quick;
            int generation = ++_generation;
            if (subject == null)
            {
                Apply(null, false);
                return;
            }

            // The GPU passes here, on the main thread; the effects, averaging and sharpening on a worker thread, so a
            // heavy look (ambient occlusion at full size) never blocks the Editor. The old picture stays up meanwhile.
            bool pixels = _state.PixelPreview;
            int size = pixels ? settings.Size : quick ? QuickRender : _renderSize;
            int factor = pixels ? settings.EffectiveSmoothing : size >= 512 ? 1 : 2;
            ItemIconLook look = settings.Look;
            int reference = pixels ? 0 : settings.Size;
            ItemIconStudio.Shot shot = ItemIconStudio.Capture(subject, size * factor, WornPreview && clothing, look);
            if (shot == null)
            {
                Apply(null, true);
                return;
            }

            _composing = Task.Run(() => ItemIconBake.Finish(shot, size, factor, look, reference));
            _composingGeneration = generation;
            _composingSize = size;
            _composingPixels = pixels;
        }

        /// <summary>Puts a finished worker result on the stage (main thread; the window calls it every update).</summary>
        public void Poll()
        {
            if (_composing == null || !_composing.IsCompleted)
            {
                return;
            }

            Task<Color32[]> task = _composing;
            _composing = null;
            if (_composingGeneration != _generation)
            {
                return;
            }

            if (task.IsFaulted || task.Result == null)
            {
                Debug.LogException(task.Exception?.GetBaseException() ?? new InvalidOperationException("Empty preview."));
                Apply(null, true);
                return;
            }

            Texture2D texture = new(_composingSize, _composingSize, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = _composingPixels ? FilterMode.Point : FilterMode.Bilinear,
            };
            texture.SetPixels32(task.Result);
            texture.Apply(false, false);
            Apply(texture, false);
        }

        private void Apply(Texture2D texture, bool failed)
        {
            _holding = false;
            DestroyPreview();
            _preview = texture;
            _failed = failed;
            SetImage(_preview);
            Rendered?.Invoke();
        }

        public void Dispose()
        {
            DestroyPreview();
            if (_checker != null)
            {
                Object.DestroyImmediate(_checker);
                _checker = null;
            }
        }

        // ── Layout ───────────────────────────────────────────────────────────

        private void BuildHeader(ItemIconEntry entry)
        {
            VisualElement nameRow = ItemIconBakerUi.Element("icon-baker__name-row");
            nameRow.Add(ItemIconBakerUi.Label(entry.DisplayName, "icon-baker__name"));
            nameRow.Add(ItemIconBakerUi.Chip(entry.Category));
            if (entry.IsVariant)
            {
                nameRow.Add(ItemIconBakerUi.Chip("Variant"));
            }

            if (entry.IsClothing && entry.Category != "Clothing")
            {
                nameRow.Add(ItemIconBakerUi.Chip("Clothing"));
            }

            nameRow.Add(ItemIconBakerUi.Element("icon-baker__spacer"));
            nameRow.Add(ItemIconBakerUi.Button("PING", () =>
                EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<GameObject>(entry.Path)), "Show the prefab in the Project window."));
            nameRow.Add(ItemIconBakerUi.Button("OPEN", () =>
                AssetDatabase.OpenAsset(AssetDatabase.LoadAssetAtPath<GameObject>(entry.Path)), "Open the prefab in Prefab Mode."));
            _header.Add(nameRow);
            _header.Add(ItemIconBakerUi.Label(entry.Path, "icon-baker__path"));
        }

        private void BuildViewport()
        {
            _frame = ItemIconBakerUi.Element("icon-baker__frame");
            _viewport = ItemIconBakerUi.Element("icon-baker__viewport");
            _viewport.tooltip = "Drag to move the item, scroll to zoom (about 6 % a step; Shift: four steps). Saved in the prefab.";
            _image = ItemIconBakerUi.Element("icon-baker__preview");
            _image.pickingMode = PickingMode.Ignore;
            _note = ItemIconBakerUi.Label(string.Empty, "icon-baker__preview-note");
            _note.pickingMode = PickingMode.Ignore;
            _viewport.Add(_image);
            if (_state.Guides)
            {
                _viewport.Add(BuildGuides());
            }

            _viewport.Add(_note);
            _viewport.RegisterCallback<PointerDownEvent>(OnPointerDown);
            _viewport.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            _viewport.RegisterCallback<PointerUpEvent>(OnPointerUp);
            _viewport.RegisterCallback<WheelEvent>(OnWheel);
            _frame.Add(_viewport);
            _area.Add(_frame);
            ApplyBackdrop();
        }

        private void BuildToolbar(ItemIconEntry entry)
        {
            _toolbar.Add(ItemIconBakerUi.Segments(Backdrops, _state.Backdrop, pick =>
            {
                _state.Backdrop = pick;
                ApplyBackdrop();
                _host.RefreshDetail(false);
            }));
            VisualElement modes = ItemIconBakerUi.Segments(Modes, _state.PixelPreview ? 1 : 0, pick =>
            {
                _state.PixelPreview = pick == 1;
                _host.RefreshDetail(true);
            }, new[] { "Rendered at the stage's size, lines in proportion to the bake: for judging shape.", "The bake's own pixels, enlarged: for judging the export." });
            modes.AddToClassList("icon-baker__stage-group");
            _toolbar.Add(modes);
            Button guides = ItemIconBakerUi.Button("GUIDES", () =>
            {
                _state.Guides = !_state.Guides;
                _host.RefreshDetail(false);
            }, "Show the centre, the fit's margin and the silhouette's box.");
            guides.EnableInClassList("icon-baker__segment--on", _state.Guides);
            guides.style.marginLeft = 12;
            _toolbar.Add(guides);
            if (entry.IsClothing)
            {
                VisualElement forms = ItemIconBakerUi.Segments(new[] { "FOLDED", "WORN" }, WornPreview ? 1 : 0, pick =>
                {
                    WornPreview = pick == 1;
                    DestroyPreview();
                    _host.RefreshDetail(true);
                }, new[] { "Hands, storage and the world: the folded pile.", "The equipment doll's worn slots: the body-shaped mesh." });
                forms.AddToClassList("icon-baker__stage-group");
                _toolbar.Add(forms);
            }
        }

        /// <summary>Fits the square frame to the stage and, when the stage's pixel size changes enough, renders again.</summary>
        private void Resize()
        {
            if (_frame == null || _area.layout.width <= 0f || float.IsNaN(_area.layout.width))
            {
                return;
            }

            float side = Mathf.Floor(Mathf.Min(_area.layout.width, _area.layout.height)) - 20f;
            side = Mathf.Max(side, 200f);
            _viewport.style.width = side;
            _viewport.style.height = side;
            int target = Mathf.Clamp(Mathf.RoundToInt(side * EditorGUIUtility.pixelsPerPoint / 128f) * 128, MinRender, MaxRender);
            if (target != _renderSize)
            {
                _renderSize = target;
                if (!_state.PixelPreview)
                {
                    Queue();
                }
            }
        }

        /// <summary>Centre lines, the fit's margin (<see cref="ItemIconAutoFrame.Fill"/>) and the silhouette's box.</summary>
        private VisualElement BuildGuides()
        {
            VisualElement guides = ItemIconBakerUi.Element("icon-baker__guides");
            VisualElement vertical = ItemIconBakerUi.Element("icon-baker__guide-line");
            vertical.AddToClassList("icon-baker__guide-line--vertical");
            VisualElement horizontal = ItemIconBakerUi.Element("icon-baker__guide-line");
            horizontal.AddToClassList("icon-baker__guide-line--horizontal");
            VisualElement safe = ItemIconBakerUi.Element("icon-baker__guide-safe");
            float margin = (1f - ItemIconAutoFrame.Fill) * 50f;
            safe.style.left = safe.style.right = safe.style.top = safe.style.bottom = Length.Percent(margin);
            _silhouetteBox = ItemIconBakerUi.Element("icon-baker__guide-box");
            foreach (VisualElement part in new[] { guides, vertical, horizontal, safe, _silhouetteBox })
            {
                part.pickingMode = PickingMode.Ignore;
                if (part != guides)
                {
                    guides.Add(part);
                }
            }

            return guides;
        }

        private void SetImage(Texture2D texture)
        {
            if (_image == null)
            {
                return;
            }

            _image.style.translate = _holding ? _heldTranslate : StyleKeyword.Null;
            _image.style.scale = _holding ? _heldScale : StyleKeyword.Null;
            _image.style.transformOrigin = _holding ? _heldOrigin : StyleKeyword.Null;
            _image.style.backgroundImage = texture != null ? new StyleBackground(texture) : new StyleBackground(StyleKeyword.Null);
            _note.text = texture != null
                ? $"{texture.width} × {texture.height}{(_state.PixelPreview ? " · BAKE PIXELS" : string.Empty)}"
                : _failed ? "NOTHING TO DRAW" : "RENDERING…";
            PlaceSilhouetteBox(texture);
        }

        /// <summary>Places the silhouette box on what the preview covers (hidden when it covers nothing).</summary>
        private void PlaceSilhouetteBox(Texture2D texture)
        {
            if (_silhouetteBox == null)
            {
                return;
            }

            if (texture == null || !ItemIconAutoFrame.TryCoverage(texture.GetPixels32(), texture.width, texture.height, out RectInt covered))
            {
                _silhouetteBox.style.display = DisplayStyle.None;
                return;
            }

            _silhouetteBox.style.display = DisplayStyle.Flex;
            _silhouetteBox.style.left = Length.Percent(100f * covered.xMin / texture.width);
            _silhouetteBox.style.right = Length.Percent(100f * (texture.width - covered.xMax) / texture.width);
            _silhouetteBox.style.bottom = Length.Percent(100f * covered.yMin / texture.height);
            _silhouetteBox.style.top = Length.Percent(100f * (texture.height - covered.yMax) / texture.height);
        }

        private void ApplyBackdrop()
        {
            if (_viewport == null)
            {
                return;
            }

            _viewport.EnableInClassList("icon-baker__viewport--hud", _state.Backdrop == 1);
            _viewport.EnableInClassList("icon-baker__viewport--light", _state.Backdrop == 3);
            if (_state.Backdrop == 0)
            {
                if (_checker == null)
                {
                    _checker = ItemIconBakerUi.Checker(CheckerSize, 16);
                }

                _viewport.style.backgroundImage = new StyleBackground(_checker);
            }
            else
            {
                _viewport.style.backgroundImage = new StyleBackground(StyleKeyword.Null);
            }
        }

        private void DestroyPreview()
        {
            if (_preview != null)
            {
                Object.DestroyImmediate(_preview);
            }

            _preview = null;
        }

        // ── Drag and wheel ───────────────────────────────────────────────────

        private void OnPointerDown(PointerDownEvent evt)
        {
            // The worn form ignores the camera (ItemIconCameraPanel says so), so dragging it would move the folded icon unseen.
            if (evt.button != 0 || _host.FocusedPath == null || WornPreview)
            {
                return;
            }

            _dragging = true;
            _dragStart = evt.position;
            _dragOffset = Vector2.zero;
            _viewport.CapturePointer(evt.pointerId);
            evt.StopPropagation();
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (!_dragging || _viewport.layout.width <= 0f)
            {
                return;
            }

            Vector2 delta = (Vector2)evt.position - _dragStart;
            _dragOffset = ItemIconCamera.SnapOffset(new Vector2(delta.x, -delta.y) / _viewport.layout.width);
            _image.style.translate = new Translate(_dragOffset.x * _viewport.layout.width, -_dragOffset.y * _viewport.layout.width);
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (!_dragging)
            {
                return;
            }

            _dragging = false;
            _viewport.ReleasePointer(evt.pointerId);
            if (_dragOffset != Vector2.zero)
            {
                Hold();
                _camera.MoveBy(_dragOffset, "drag");
            }
        }

        private void OnWheel(WheelEvent evt)
        {
            Item item = _host.Subject;
            if (item == null || WornPreview || Mathf.Approximately(evt.delta.y, 0f))
            {
                return;
            }

            float current = ItemIconCamera.Framing(item).Zoom;
            if (_pendingZoom <= 0f)
            {
                // A burst of wheel steps zooms about where the cursor was at its first step; the picture scales about
                // the same point meanwhile, so what is saved matches what was shown.
                Vector2 local = _viewport.WorldToLocal(evt.mousePosition);
                float side = Mathf.Max(1f, _viewport.layout.width);
                _zoomAnchor = new Vector2((local.x / side) - 0.5f, 0.5f - (local.y / side));
                _image.style.transformOrigin = new TransformOrigin(local.x, local.y, 0f);
            }

            float from = _pendingZoom > 0f ? _pendingZoom : current;
            _pendingZoom = ItemIconCamera.StepZoom(from, evt.delta.y < 0f ? 1 : -1, evt.shiftKey ? 4 : 1);
            float scale = _pendingZoom / current;
            _image.style.scale = new Scale(new Vector2(scale, scale));
            _note.text = $"ZOOM {Mathf.RoundToInt(_pendingZoom * 100f)}%";
            _zoomCommit?.Pause();
            _zoomCommit = _viewport.schedule.Execute(CommitPendingZoom).StartingIn(ZoomCommitDelayMs);
            evt.StopPropagation();
        }

        private void Hold()
        {
            _holding = true;
            _heldTranslate = _image.style.translate;
            _heldScale = _image.style.scale;
            _heldOrigin = _image.style.transformOrigin;
        }

        private void CommitPendingZoom()
        {
            if (_pendingZoom <= 0f)
            {
                return;
            }

            float zoom = _pendingZoom;
            _pendingZoom = -1f;
            Hold();
            _camera.ZoomTo(zoom, _zoomAnchor);
        }
    }
}
#endif
