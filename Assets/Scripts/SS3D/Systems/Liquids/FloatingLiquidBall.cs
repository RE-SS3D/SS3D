#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using Coimbra;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.Liquids;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// One ball of liquid floating over a floor tile (<see cref="FloatingLiquidView"/>), as big as its litres
    /// (<see cref="MapEditorLiquids.BallRadius"/>) and coloured like the pool it will make. It bobs, falls and flattens on
    /// the floor here; its surface wobbles in the shader.
    /// </summary>
    [AddComponentMenu("")]
    internal sealed class FloatingLiquidBall : MonoBehaviour
    {
        // How much is left to see of one that has spilled already.
        private const float SpilledStrength = 0.35f;

        // How fast it grows or shrinks to its size: most of the way in a seventh of a second.
        private const float SizeRate = 14f;

        // Metres it bobs up and down, and how fast.
        private const float Bob = 0.02f;
        private const float BobSpeed = 1.6f;

        // Landing: seconds it takes to flatten, and how wide and how flat it gets, in times its radius.
        private const float FlattenSeconds = 0.1f;
        private const float FlatWidth = 1.7f;
        private const float FlatHeight = 0.05f;

        private static readonly int DeepId = Shader.PropertyToID("_Deep");
        private static readonly int ThinId = Shader.PropertyToID("_Thin");
        private static readonly int SurfaceId = Shader.PropertyToID("_Surface");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        private static readonly int FloorYId = Shader.PropertyToID("_FloorY");
        private static readonly int StrengthId = Shader.PropertyToID("_Strength");

        private static Mesh Sphere;
        private static MaterialPropertyBlock Properties;

        private MeshRenderer _renderer;
        private TileCoord _tile;
        private State _state;
        private float _seed;
        private float _floorY;
        private float _height;
        private float _radius;
        private float _targetRadius;
        private float _speed;
        private float _flattened;

        private enum State
        {
            Floating,
            Vanishing,
            Falling,
            Landed,
        }

        /// <summary>An empty ball over a tile. Null without the catalog's material.</summary>
        public static FloatingLiquidBall Create(TileCoord tile)
        {
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            if (catalog == null || catalog.BallMaterial == null)
            {
                return null;
            }

            GameObject shown = new(nameof(FloatingLiquidBall));
            shown.AddComponent<MeshFilter>().sharedMesh = GetSphere();
            FloatingLiquidBall ball = shown.AddComponent<FloatingLiquidBall>();
            ball._renderer = shown.AddComponent<MeshRenderer>();
            ball._renderer.sharedMaterial = catalog.BallMaterial;
            ball._renderer.shadowCastingMode = ShadowCastingMode.Off;
            ball._renderer.lightProbeUsage = LightProbeUsage.Off;
            ball._renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            ball._tile = tile;
            ball._seed = Mathf.Repeat(tile.Grid.x * 1.7f + tile.Grid.y * 3.1f, 2f * Mathf.PI);
            return ball;
        }

        public void Fill(in FloorLiquidMix mix, float floorY, bool isSpilled)
        {
            _floorY = floorY;
            float litres = mix.Total;
            _targetRadius = MapEditorLiquids.BallRadius(litres);
            _height = MapEditorLiquids.BallHeight(litres);

            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            if (kinds != null)
            {
                FloorLiquidLook look = FloorLiquidLook.Of(kinds, mix, 0f);
                Properties ??= new MaterialPropertyBlock();
                Properties.SetVector(DeepId, look.Deep);
                Properties.SetVector(ThinId, look.Thin);
                Properties.SetVector(SurfaceId, look.Surface);
                Properties.SetFloat(SeedId, _seed);
                Properties.SetFloat(FloorYId, floorY);
                Properties.SetFloat(StrengthId, isSpilled ? SpilledStrength : 1f);
                _renderer.SetPropertyBlock(Properties);
            }

            Place();
        }

        /// <summary>Erased: it shrinks away where it floats.</summary>
        public void Vanish()
        {
            _state = State.Vanishing;
            _targetRadius = 0f;
        }

        public void Fall()
        {
            _state = State.Falling;
            _radius = _targetRadius;
        }

        private void Update()
        {
            float step = Time.deltaTime;
            switch (_state)
            {
                case State.Falling:
                    _speed += -Physics.gravity.y * step;
                    _height -= _speed * step;
                    if (_height <= _radius)
                    {
                        _height = _radius;
                        _state = State.Landed;
                    }

                    break;
                case State.Landed:
                    _flattened += step / FlattenSeconds;
                    if (_flattened >= 1f)
                    {
                        gameObject.Dispose(true);
                        return;
                    }

                    break;
                default:
                    _radius = Mathf.Lerp(_radius, _targetRadius, 1f - Mathf.Exp(-SizeRate * step));
                    if (_state == State.Vanishing && _radius < 0.01f)
                    {
                        gameObject.Dispose(true);
                        return;
                    }

                    break;
            }

            Place();
        }

        private void Place()
        {
            float wide = _radius * Mathf.Lerp(1f, FlatWidth, _flattened);
            float tall = _radius * Mathf.Lerp(1f, FlatHeight, _flattened);
            float y = _state switch
            {
                State.Landed => tall,
                State.Falling => _height,
                _ => _height + Bob * Mathf.Sin(Time.time * BobSpeed + _seed),
            };

            transform.position = new Vector3(_tile.Grid.x, _floorY + y, _tile.Grid.y);
            transform.localScale = new Vector3(wide, tall, wide) * 2f;
        }

        private static Mesh GetSphere()
        {
            if (Sphere == null)
            {
                GameObject primitive = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Sphere = primitive.GetComponent<MeshFilter>().sharedMesh;
                primitive.Dispose(true);
            }

            return Sphere;
        }
    }
}
