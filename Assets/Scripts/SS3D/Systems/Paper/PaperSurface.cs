using SS3D.Core.Behaviours;
using UnityEngine;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// Client: shows a <see cref="NetworkedCanvas"/>' sides on the item's page renderers (one per side). A written
    /// side gets a pooled texture drawn by <see cref="CanvasBaker"/>; a blank side shows the plain paper colour and
    /// takes no texture. Guard rails: a side is drawn only after it changes, only while its renderer is on screen and
    /// within <see cref="CanvasLimits.MaxBakeDistance"/> of the camera, and checks run a few times a second, not
    /// every frame. The canvas is the object's own, or another one set with <see cref="SetSource"/> (a paper
    /// bundle shows its top sheet). A sheet that was crumpled and smoothed out shows a little grey.
    /// </summary>
    public sealed class PaperSurface : MonoBehaviour, CanvasTexturePool.IOwner
    {
        private const float CheckInterval = 0.25f;
        private const float WrinkledTint = 0.88f;

        /// <summary>The SS3D-Art sheet's size in metres (width, height).</summary>
        public static readonly Vector2 SheetSize = new(0.246f, 0.323f);

        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [Tooltip("One renderer per canvas side: front, then back.")]
        [SerializeField]
        private Renderer[] _sides = new Renderer[2];

        private NetworkedCanvas _canvas;
        private PaperForm _form;
        private RenderTexture[] _textures;
        private bool[] _dirty;
        private MaterialPropertyBlock _block;
        private float _nextCheck;

#if UNITY_EDITOR
        /// <summary>Editor recipes.</summary>
        public void EditorSetSides(Renderer[] sides) => _sides = sides;
#endif

        /// <summary>The canvas whose sides these renderers show.</summary>
        public NetworkedCanvas Source => _canvas;

        private void Awake()
        {
            _canvas = GetComponent<NetworkedCanvas>();
            _textures = new RenderTexture[_sides.Length];
            _dirty = new bool[_sides.Length];
            _block = new MaterialPropertyBlock();
            for (int i = 0; i < _dirty.Length; i++)
            {
                _dirty[i] = true;
            }

            DedicatedServer.TurnOff(this);
        }

        private void OnEnable()
        {
            if (_canvas != null)
            {
                _canvas.SideChanged += HandleSideChanged;
            }

            if (_form == null && TryGetComponent(out _form))
            {
                _form.ShapeChanged += HandleShapeChanged;
            }

            MarkAllDirty();
        }

        private void OnDisable()
        {
            if (_canvas != null)
            {
                _canvas.SideChanged -= HandleSideChanged;
            }

            if (_form != null)
            {
                _form.ShapeChanged -= HandleShapeChanged;
                _form = null;
            }
        }

        /// <summary>Shows another canvas's sides (or none: plain paper).</summary>
        public void SetSource(NetworkedCanvas canvas)
        {
            if (canvas == _canvas)
            {
                return;
            }

            if (_canvas != null && isActiveAndEnabled)
            {
                _canvas.SideChanged -= HandleSideChanged;
            }

            _canvas = canvas;
            if (_canvas != null && isActiveAndEnabled)
            {
                _canvas.SideChanged += HandleSideChanged;
            }

            MarkAllDirty();
        }

        private void HandleShapeChanged(PaperShape shape) => MarkAllDirty();

        private void MarkAllDirty()
        {
            if (_dirty == null)
            {
                return;
            }

            for (int i = 0; i < _dirty.Length; i++)
            {
                _dirty[i] = true;
            }

            _nextCheck = 0f;
        }

        private float Tint => _form != null && _form.Wrinkled ? WrinkledTint : 1f;

        private void OnDestroy()
        {
            for (int i = 0; i < _textures.Length; i++)
            {
                if (_textures[i] != null)
                {
                    CanvasTexturePool.Return(_textures[i]);
                    _textures[i] = null;
                }
            }
        }

        private void HandleSideChanged(int side)
        {
            if (side >= 0 && side < _dirty.Length)
            {
                _dirty[side] = true;
                _nextCheck = 0f;
            }
        }

        public void OnTextureReclaimed(RenderTexture texture)
        {
            for (int i = 0; i < _textures.Length; i++)
            {
                if (_textures[i] == texture)
                {
                    _textures[i] = null;
                    _dirty[i] = true;
                    ShowBlank(i);
                }
            }
        }

        private void Update()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null || Time.unscaledTime < _nextCheck)
            {
                return;
            }

            _nextCheck = Time.unscaledTime + CheckInterval;
            Camera camera = Camera.main;
            for (int side = 0; side < _sides.Length; side++)
            {
                Renderer renderer = _sides[side];
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
                {
                    continue;
                }

                bool onScreen = renderer.isVisible
                    && camera != null
                    && Vector3.Distance(camera.transform.position, renderer.bounds.center) <= CanvasLimits.MaxBakeDistance;
                if (onScreen && _textures[side] != null)
                {
                    CanvasTexturePool.Touch(_textures[side]);
                }

                if (!_dirty[side])
                {
                    continue;
                }

                if (_canvas == null || side >= _canvas.SideCount || _canvas.IsBlank(side))
                {
                    if (_textures[side] != null)
                    {
                        CanvasTexturePool.Return(_textures[side]);
                        _textures[side] = null;
                    }

                    ShowBlank(side);
                    _dirty[side] = false;
                    continue;
                }

                if (!onScreen)
                {
                    continue;
                }

                if (_textures[side] == null)
                {
                    _textures[side] = CanvasTexturePool.Rent(this, CanvasBaker.TextureWidth, CanvasBaker.TextureHeightFor(_canvas));
                }

                CanvasBaker.Enqueue(_canvas, side, _textures[side]);
                ShowTexture(side, _textures[side]);
                _dirty[side] = false;
            }
        }

        private void ShowBlank(int side)
        {
            Renderer renderer = _sides[side];
            if (renderer == null)
            {
                return;
            }

            renderer.GetPropertyBlock(_block);
            _block.SetTexture(BaseMap, Texture2D.whiteTexture);
            Color paper = _canvas != null ? (Color)_canvas.PaperColor : new Color32(244, 241, 232, 255);
            _block.SetColor(BaseColor, paper * Tint);
            renderer.SetPropertyBlock(_block);
        }

        private void ShowTexture(int side, Texture texture)
        {
            Renderer renderer = _sides[side];
            if (renderer == null)
            {
                return;
            }

            renderer.GetPropertyBlock(_block);
            _block.SetTexture(BaseMap, texture);
            _block.SetColor(BaseColor, new Color(Tint, Tint, Tint, 1f));
            renderer.SetPropertyBlock(_block);
        }
    }
}
