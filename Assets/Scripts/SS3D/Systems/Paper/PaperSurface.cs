using UnityEngine;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// Client: shows a <see cref="NetworkedCanvas"/>' sides on the item's page renderers (one per side). A written
    /// side gets a pooled texture drawn by <see cref="CanvasBaker"/>; a blank side shows the plain paper colour and
    /// takes no texture. Guard rails: a side is drawn only after it changes, only while its renderer is on screen and
    /// within <see cref="CanvasLimits.MaxBakeDistance"/> of the camera, and checks run a few times a second, not
    /// every frame.
    /// </summary>
    [RequireComponent(typeof(NetworkedCanvas))]
    public sealed class PaperSurface : MonoBehaviour, CanvasTexturePool.IOwner
    {
        private const float CheckInterval = 0.25f;

        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [Tooltip("One renderer per canvas side: front, then back.")]
        [SerializeField]
        private Renderer[] _sides = new Renderer[2];

        private NetworkedCanvas _canvas;
        private RenderTexture[] _textures;
        private bool[] _dirty;
        private MaterialPropertyBlock _block;
        private float _nextCheck;

#if UNITY_EDITOR
        /// <summary>Editor recipes.</summary>
        public void EditorSetSides(Renderer[] sides) => _sides = sides;
#endif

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
        }

        private void OnEnable() => _canvas.SideChanged += HandleSideChanged;

        private void OnDisable() => _canvas.SideChanged -= HandleSideChanged;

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

                if (_canvas.IsBlank(side))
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
            _block.SetColor(BaseColor, (Color)_canvas.PaperColor);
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
            _block.SetColor(BaseColor, Color.white);
            renderer.SetPropertyBlock(_block);
        }
    }
}
