using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// One fire over every burning spot of floor near the camera, with no seams between tiles. Its owner marks what burns
    /// (<see cref="TryRestart"/>, <see cref="Burn"/>, <see cref="Show"/>); <c>Combat/FlameBed.shader</c> draws it for
    /// <see cref="FlameRendererFeature"/>. Spots kindle and die down smoothly on their own.
    /// </summary>
    public sealed class FlameBed : MonoBehaviour
    {
        /// <summary>Metres from what burns to the fire's top: under the wall tops, on a floor. As BED_HEIGHT in the shader.</summary>
        private const float Height = 2.05f;

        /// <summary>Metres one spot can burn above the lowest, at the most: a flooded room beside a puddle. As BED_RISE.</summary>
        private const float MostRise = 2.5f;

        // The map covers this many tiles a side around the camera's focus, and wraps: a spot keeps its texel as the camera moves.
        private const int Tiles = 36;
        private const int TexelsPerTile = 3;
        private const int Side = Tiles * TexelsPerTile;
        private const float SoftEdge = 0.35f;
        private const float RedrawSeconds = 0.05f;
        private const float KindlePerSecond = 3f;
        private const float DiePerSecond = 1.5f;

        private static readonly int BedId = Shader.PropertyToID("_Bed");
        private static readonly int BoxId = Shader.PropertyToID("_Box");
        private static readonly int LeanId = Shader.PropertyToID("_Lean");
        private static readonly int CloudId = Shader.PropertyToID("_Cloud");
        private static readonly int SamplingId = Shader.PropertyToID("_Sampling");
        private static readonly int TopId = Shader.PropertyToID("_Top");

        private readonly float[] _aim = new float[Side * Side];
        private readonly float[] _now = new float[Side * Side];
        private readonly float[] _heights = new float[Side * Side];

        // Two bytes a texel: how hard it burns, and that times its rise over the lowest, so blending weighs the rise by fire.
        private readonly byte[] _texels = new byte[Side * Side * 2];

        private Texture2D _map;
        private Material _material;
        private float _waited = RedrawSeconds;
        private int _lowX;
        private int _lowZ;
        private float _floorY;
        private float _nextFloorY;

        // Texels of the world that may burn: what the map shows, and what was marked since TryRestart. Only these are gone over.
        private Patch _shown = Patch.None;
        private Patch _marked = Patch.None;

        /// <summary>Something burns, or is still dying down.</summary>
        public bool IsLit => gameObject.activeSelf;

        /// <param name="cloud">Heat of the fire rolling through the gas above the flames, 0 for a fire with none.</param>
        /// <returns>Null when the shader is missing (stripped server build).</returns>
        public static FlameBed Create(Transform parent, string name, float cloud)
        {
            Shader shader = Resources.Load<Shader>("Combat/FlameBed");
            if (shader == null)
                return null;

            GameObject host = new(name);
            host.SetActive(false);
            host.transform.SetParent(parent, false);
            FlameBed bed = host.AddComponent<FlameBed>();
            bed._map = new Texture2D(Side, Side, TextureFormat.RG16, false, true)
            {
                name = name, hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear,
            };
            bed._material = new Material(shader) { name = name, hideFlags = HideFlags.HideAndDontSave };
            bed._material.SetTexture(BedId, bed._map);
            bed._material.SetFloat(CloudId, cloud);
            host.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            MeshRenderer drawn = host.AddComponent<MeshRenderer>();
            drawn.sharedMaterial = bed._material;
            drawn.shadowCastingMode = ShadowCastingMode.Off;
            drawn.receiveShadows = false;
            drawn.lightProbeUsage = LightProbeUsage.Off;
            drawn.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            host.AddComponent<FlameSource>();
            return bed;
        }

        /// <summary>Starts a new picture of what burns. False while the last one is fresh: mark nothing and don't show.</summary>
        public bool TryRestart(Vector3 focus, float seconds)
        {
            _waited += seconds;
            if (_waited < RedrawSeconds)
                return false;

            _lowX = Mathf.FloorToInt(focus.x * TexelsPerTile) - Side / 2;
            _lowZ = Mathf.FloorToInt(focus.z * TexelsPerTile) - Side / 2;
            System.Array.Clear(_aim, 0, _aim.Length);
            _nextFloorY = float.MaxValue;
            _marked = Patch.None;
            return true;
        }

        /// <summary>Marks a round spot as burning, its flames standing on <paramref name="at"/>. Spots that touch melt into one.</summary>
        public void Burn(Vector3 at, float reach, float strength)
        {
            float x = at.x, z = at.z;
            _nextFloorY = Mathf.Min(_nextFloorY, at.y);
            float outer = reach + SoftEdge;
            int fromX = Mathf.Max(_lowX, Mathf.FloorToInt((x - outer) * TexelsPerTile));
            int toX = Mathf.Min(_lowX + Side - 1, Mathf.FloorToInt((x + outer) * TexelsPerTile));
            int fromZ = Mathf.Max(_lowZ, Mathf.FloorToInt((z - outer) * TexelsPerTile));
            int toZ = Mathf.Min(_lowZ + Side - 1, Mathf.FloorToInt((z + outer) * TexelsPerTile));
            _marked = _marked.With(new Patch(fromX, fromZ, toX, toZ));
            for (int texelZ = fromZ; texelZ <= toZ; texelZ++)
            {
                float offZ = (texelZ + 0.5f) / TexelsPerTile - z;
                int row = Wrap(texelZ) * Side;
                for (int texelX = fromX; texelX <= toX; texelX++)
                {
                    float offX = (texelX + 0.5f) / TexelsPerTile - x;
                    float share = Mathf.Clamp01((outer - Mathf.Sqrt(offX * offX + offZ * offZ)) / (2f * SoftEdge));
                    int texel = row + Wrap(texelX);

                    // As strong as the strongest spot, filled in where the soft edges of several meet.
                    float add = share * strength;
                    if (add > _aim[texel])
                        _heights[texel] = at.y;

                    float most = Mathf.Max(_aim[texel], add);
                    _aim[texel] = Mathf.Min(1f, most + Mathf.Min(_aim[texel], add) * (1f - most));
                }
            }
        }

        /// <summary>Draws what was marked since <see cref="TryRestart"/>.</summary>
        /// <param name="lean">Metres the flames' tips lean, on x and z.</param>
        public void Show(Vector2 lean)
        {
            float seconds = Mathf.Min(_waited, 0.2f);
            _waited = 0f;
            float highest = float.MinValue;

            // With nothing marked, what is left dies down where it stood.
            _floorY = _nextFloorY < float.MaxValue ? _nextFloorY : _floorY;
            int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
            Patch window = new(_lowX, _lowZ, _lowX + Side - 1, _lowZ + Side - 1);
            ForgetBeyond(window);
            Patch live = _shown.Within(window).With(_marked);
            for (int z = live.LowZ; z <= live.HighZ; z++)
            {
                int row = Wrap(z) * Side;
                for (int x = live.LowX; x <= live.HighX; x++)
                {
                    int texel = row + Wrap(x);
                    float now = _now[texel], aim = _aim[texel];
                    if (now <= 0f && aim <= 0f)
                    {
                        _texels[texel * 2] = 0;
                        _texels[texel * 2 + 1] = 0;
                        continue;
                    }

                    now = Mathf.MoveTowards(now, aim, (aim > now ? KindlePerSecond : DiePerSecond) * seconds);
                    _now[texel] = now;
                    float rise = Mathf.Clamp01((_heights[texel] - _floorY) / MostRise);
                    _texels[texel * 2] = (byte)(now * 255f);
                    _texels[texel * 2 + 1] = (byte)Mathf.RoundToInt(now * rise * 255f);
                    highest = Mathf.Max(highest, _heights[texel]);
                    minX = Mathf.Min(minX, x);
                    maxX = Mathf.Max(maxX, x);
                    minZ = Mathf.Min(minZ, z);
                    maxZ = Mathf.Max(maxZ, z);
                }
            }

            _shown = new Patch(minX, minZ, maxX, maxZ);
            gameObject.SetActive(maxX >= minX);
            if (!IsLit)
                return;

            _map.SetPixelData(_texels, 0);
            _map.Apply(false, false);
            float top = Mathf.Clamp(highest - _floorY, 0f, MostRise) + Height;
            Vector2 low = new Vector2(minX - 1, minZ - 1) / TexelsPerTile;
            Vector2 high = new Vector2(maxX + 2, maxZ + 2) / TexelsPerTile;
            transform.position = new Vector3((low.x + high.x) * 0.5f, _floorY + top * 0.5f, (low.y + high.y) * 0.5f);
            transform.localScale = new Vector3(high.x - low.x, top, high.y - low.y);
            _material.SetFloat(TopId, top);
            _material.SetVector(SamplingId, QualitySettings.GetQualityLevel() == 0
                ? new Vector4(4.5f, 4f, 24f, 0f)
                : new Vector4(9f, 6f, 48f, 0f));
            _material.SetVector(BoxId, new Vector4(low.x, low.y, high.x, high.y));
            _material.SetVector(LeanId, new Vector4(lean.x, lean.y, _floorY, Tiles));
        }

        /// <summary>Puts it out at once.</summary>
        public void Clear()
        {
            System.Array.Clear(_now, 0, _now.Length);
            System.Array.Clear(_texels, 0, _texels.Length);
            _shown = Patch.None;
            _waited = RedrawSeconds;
            gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            CoreUtils.Destroy(_map);
            CoreUtils.Destroy(_material);
        }

        // The camera moved on: the map's texels wrap, so what burnt out there would show at the other edge.
        private void ForgetBeyond(Patch window)
        {
            if (_shown.IsEmpty || window.Holds(_shown))
                return;

            for (int z = _shown.LowZ; z <= _shown.HighZ; z++)
            {
                int row = Wrap(z) * Side;
                for (int x = _shown.LowX; x <= _shown.HighX; x++)
                {
                    if (window.Holds(new Patch(x, z, x, z)))
                        continue;

                    int texel = row + Wrap(x);
                    _now[texel] = 0f;
                    _texels[texel * 2] = 0;
                    _texels[texel * 2 + 1] = 0;
                }
            }
        }

        private static int Wrap(int texel) => ((texel % Side) + Side) % Side;

        /// <summary>A rectangle of the world's texels, its edges included; empty while low is over high.</summary>
        private readonly struct Patch
        {
            public static readonly Patch None = new(int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);

            public readonly int LowX;
            public readonly int LowZ;
            public readonly int HighX;
            public readonly int HighZ;

            public Patch(int lowX, int lowZ, int highX, int highZ)
            {
                LowX = lowX;
                LowZ = lowZ;
                HighX = highX;
                HighZ = highZ;
            }

            public bool IsEmpty => LowX > HighX || LowZ > HighZ;

            public bool Holds(Patch other) =>
                other.LowX >= LowX && other.HighX <= HighX && other.LowZ >= LowZ && other.HighZ <= HighZ;

            public Patch With(Patch other) =>
                IsEmpty ? other
                : other.IsEmpty ? this
                : new Patch(Mathf.Min(LowX, other.LowX), Mathf.Min(LowZ, other.LowZ), Mathf.Max(HighX, other.HighX), Mathf.Max(HighZ, other.HighZ));

            public Patch Within(Patch other) =>
                new(Mathf.Max(LowX, other.LowX), Mathf.Max(LowZ, other.LowZ), Mathf.Min(HighX, other.HighX), Mathf.Min(HighZ, other.HighZ));
        }
    }
}
