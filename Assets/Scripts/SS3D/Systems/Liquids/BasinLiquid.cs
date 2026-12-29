using System.Collections.Generic;
using SS3D.Systems.Substances;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// The liquid standing in a wide open basin (a hydroponics tray), drawn as the pools on the floor are: the same shader and
    /// the same look worked out from what is in it (<see cref="FloorLiquidLook"/>), so the bottom shows bent through it with
    /// light playing over it. Its surface rises and falls with how full the vessel is. For a cup or a bucket, which tips and
    /// sloshes in a hand, use <see cref="LiquidSurface"/>. Presentation only; it runs no frame while the level stands still.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class BasinLiquid : MonoBehaviour
    {
        // Seconds it takes to rise from empty to full.
        private const float RiseSeconds = 1f;

        // Metres of liquid that any at all stands, or the shader would cut the last of it away as a pool's edge.
        private const float LeastDepth = 0.004f;

        // Metres it is shaded as deep as, at most: over this the shader takes it for a flood, whose ripples and the light on the
        // floor under it fade out.
        private const float ShadedDepth = 0.12f;

        // What is dissolved in the liquid there is most of tints it, as this share of the ink it is on a floor: a splash of dark
        // fertiliser would turn a whole tray of water nearly black.
        private const float DissolvedInk = 0.2f;

        [SerializeField] private SubstanceContainer _container;

        [Tooltip("The basin's outline seen from above (this object's x and z), clockwise. It may run a little into the walls.")]
        [SerializeField] private Vector2[] _outline;

        [Tooltip("How high the basin's bottom lies (x) and how high it stands full (y), in this object's space, metres.")]
        [SerializeField] private Vector2 _height = new(0f, 0.1f);

        private Mesh _mesh;
        private MeshFilter _filter;
        private FloorLiquidVertex[] _vertices;
        private FloorLiquidLook _look;
        private bool _hasLook;
        private float _shown = -1f;

        private void Awake()
        {
            _filter = GetComponent<MeshFilter>();
            _vertices = new FloorLiquidVertex[_outline.Length];
            _mesh = new Mesh { name = nameof(BasinLiquid), hideFlags = HideFlags.DontSave };
            _mesh.MarkDynamic();
            _mesh.SetVertexBufferParams(_vertices.Length, FloorLiquidMeshes.Layout);
            var indices = new List<ushort>();
            for (int i = 2; i < _outline.Length; i++)
            {
                indices.Add(0);
                indices.Add((ushort)(i - 1));
                indices.Add((ushort)i);
            }

            _mesh.SetIndices(indices, MeshTopology.Triangles, 0, false);
            _container.ContentsChanged += HandleContentsChanged;
        }

        private void OnDestroy()
        {
            _container.ContentsChanged -= HandleContentsChanged;
            Destroy(_mesh);
        }

        private void HandleContentsChanged(SubstanceContainer container)
        {
            _hasLook = false;
            enabled = true;
        }

        private void Update()
        {
            if (!_hasLook && !TryLook())
            {
                return;
            }

            float full = _container.CapacityMl > 0f ? Mathf.Clamp01(_container.CurrentVolumeMl / _container.CapacityMl) : 0f;
            // Where it stood when it came into being isn't news.
            _shown = _shown < 0f ? full : Mathf.MoveTowards(_shown, full, Time.deltaTime / RiseSeconds);
            // Dry, there is nothing to draw.
            _filter.sharedMesh = _shown > 0f ? _mesh : null;
            if (_shown > 0f)
            {
                Draw();
            }

            enabled = _shown != full;
        }

        // False until the station's reagents are up.
        private bool TryLook()
        {
            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            if (kinds == null)
            {
                return false;
            }

            // Emptied, it keeps the look it had while the last of it sinks away.
            FloorLiquidMix mix = kinds.MixOf(_container.Entries);
            if (mix.Total > 0f)
            {
                mix.Litres = math.select(mix.Litres * DissolvedInk, mix.Litres, mix.Kinds == mix.Main);
                _look = FloorLiquidLook.Of(kinds, mix, 0f);
            }

            _hasLook = true;
            return true;
        }

        private void Draw()
        {
            float depth = Mathf.Max(LeastDepth, (_height.y - _height.x) * _shown);
            var vertex = new FloorLiquidVertex
            {
                Normal = new float3(0f, 1f, 0f),
                Data = new float4(Mathf.Min(depth, ShadedDepth), 0f, 0f, 0f),
                Deep = new half4(_look.Deep),
                Thin = new half4(_look.Thin),
                Surface = new half4(_look.Surface),
                // Whole: the basin holds it, so the last of it doesn't break up into patches as a film on a floor does.
                Bits = new half4(new float4(_look.Speckle, 1f, _look.Sheet)),
                Marks = new half4(_look.Marks),
                // Held: without gravity it stays in its basin.
                Held = new half4(new float4(1f, 0f, 0f, 0f)),
            };
            for (int i = 0; i < _vertices.Length; i++)
            {
                vertex.Position = new float3(_outline[i].x, _height.x + depth, _outline[i].y);
                _vertices[i] = vertex;
            }

            _mesh.SetVertexBufferData(_vertices, 0, 0, _vertices.Length, 0, MeshUpdateFlags.DontRecalculateBounds);
            _mesh.RecalculateBounds();
        }
    }
}
