using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// The top of the liquid in an open container, where anyone can see it: a disc that rises as it fills and takes the colour
    /// of what's in it, again whenever that changes (a reaction keeps the volume and changes the colour). Presentation only, from
    /// what the container already sends.
    /// </summary>
    public sealed class LiquidSurface : MonoBehaviour
    {
        // Seconds it takes to rise from empty to full.
        private const float RiseSeconds = 0.5f;

        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [SerializeField] private SubstanceContainer _container;

        [Tooltip("A disc one metre in radius, lying flat.")]
        [SerializeField] private Renderer _surface;

        [Tooltip("Metres up the container the liquid stands with next to nothing in it (x) and full (y), and how far it reaches "
                 + "from the middle there.")]
        [SerializeField] private Vector2 _height = new(0f, 0.1f);
        [SerializeField] private Vector2 _radius = new(0.03f, 0.04f);

        private MaterialPropertyBlock _block;
        private float _shown = -1f;
        private float _volume = -1f;
        private bool _changed = true;

        // Hidden until it knows what it holds: an item's icon is a photo of a fresh copy, and shows it empty.
        private void Awake() => _surface.gameObject.SetActive(false);

        private void OnEnable()
        {
            _changed = true;
            if (_container != null)
            {
                _container.ContentsChanged += HandleContentsChanged;
            }
        }

        private void OnDisable()
        {
            if (_container != null)
            {
                _container.ContentsChanged -= HandleContentsChanged;
            }
        }

        private void HandleContentsChanged(SubstanceContainer container) => _changed = true;

        private void Update()
        {
            float capacity = _container.CapacityMl;
            float volume = _container.CurrentVolumeMl;
            float full = capacity > 0f ? Mathf.Clamp01(volume / capacity) : 0f;
            if (volume != _volume || _changed)
            {
                _volume = volume;
                _changed = false;
                _block ??= new MaterialPropertyBlock();
                Color colour = _container.GetBlendColor();
                colour.a = 1f;
                _block.SetColor(ColorId, colour);
                _surface.SetPropertyBlock(_block);
                _surface.gameObject.SetActive(!_container.IsEmpty);
            }

            if (full == _shown)
            {
                return;
            }

            // Where it was when this container came into being isn't news.
            _shown = _shown < 0f ? full : Mathf.MoveTowards(_shown, full, Time.deltaTime / RiseSeconds);
            float radius = Mathf.Lerp(_radius.x, _radius.y, _shown);
            Transform surface = _surface.transform;
            surface.localPosition = new Vector3(0f, Mathf.Lerp(_height.x, _height.y, _shown), 0f);
            surface.localScale = new Vector3(radius, 1f, radius);
        }
    }
}
