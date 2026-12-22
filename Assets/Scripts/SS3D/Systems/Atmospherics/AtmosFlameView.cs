using System.Collections.Generic;
using Coimbra;
using SS3D.Rendering.URP;
using SS3D.Systems.Atmospherics.Visualization;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// Flames, sparks and firelight in burning gas near the camera. The gas passes keep drawing the cloud itself, and the
    /// fire rolls through it (<see cref="FlameBed"/>). Reads the fire atlas the gas shaders read, so
    /// hosts and pure clients show the same fire with no traffic of its own. The flames lean with the wind.
    /// </summary>
    public sealed class AtmosFlameView : MonoBehaviour
    {
        /// <summary>Tiles from the middle of the view that get flames: past the screen's edge at the farthest zoom.</summary>
        private const int Reach = 14;
        private const float LeastFire = 0.05f;
        private const float FullFire = 0.6f;
        private const float TileReach = 0.7f;
        private const float CloudHeat = 0.35f;
        private const float WindMetresPerSecond = 2.5f;
        private const float LeanMetres = 0.6f;
        private const float EmbersPerTile = 1.6f;

        // One light for each block of this many tiles a side, for the brightest blocks.
        private const int LightBlock = 3;
        private const int MostLights = 8;
        private const float LightRange = 5f;
        private const float LightIntensity = 1.6f;
        private const float LightFadePerSecond = 3f;

        private static readonly Color LightColour = new(1f, 0.32f, 0.06f);

        private readonly List<Tile> _burning = new();
        private readonly Dictionary<Vector2Int, Vector4> _blocks = new();
        private readonly Dictionary<Vector2Int, Light> _lit = new();
        private readonly Stack<Light> _spare = new();
        private readonly List<Vector2Int> _dark = new();

        private Material _emberMaterial;
        private GameObject _host;
        private FlameBed _flames;
        private ParticleSystem _embers;

        /// <summary>Gas burns in view, or its flames are still dying down.</summary>
        public bool ShowsFlames => _flames != null && _flames.IsLit;

        private readonly struct Tile
        {
            public readonly float X;
            public readonly float Z;
            public readonly float Strength;

            public Tile(float x, float z, float strength)
            {
                X = x;
                Z = z;
                Strength = strength;
            }
        }

        private void Awake()
        {
            _emberMaterial = FlameParticleStyle.CreateMaterial(FlameParticleStyle.Kind.Ember, 3f);
            enabled = _emberMaterial != null && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
        }

        private void Update()
        {
            _burning.Clear();
            _blocks.Clear();
            bool shown = !AtmosRenderContext.IsRenderingSuppressed;
            Vector3 focus = default;
            Vector2 wind = default;
            if (shown && AtmosRenderContext.TryGetRequest(out AtmosRenderContext.Request request)
                && AtmosRenderContext.TryGetSnapshot(out AtmosRenderContext.Snapshot snapshot) && snapshot.FireData != null)
            {
                focus = request.GroundFocus();
                FindFires(focus, snapshot);
                if (_burning.Count > 0)
                {
                    EnsureHost();
                    wind = Spark(snapshot, Mathf.Min(Time.deltaTime, 0.05f));
                }
            }

            if (_host == null)
                return;

            if (!shown)
            {
                if (_flames != null)
                    _flames.Clear();
                _embers.Clear();
            }
            else if (_flames != null && _flames.TryRestart(focus, Time.deltaTime))
            {
                foreach (Tile tile in _burning)
                    _flames.Burn(new Vector3(tile.X, 0f, tile.Z), TileReach, Mathf.Lerp(0.35f, 1f, tile.Strength));
                _flames.Show(wind * LeanMetres);
            }

            bool lit = Shine(Time.deltaTime);
            if (_burning.Count == 0 && !lit && !ShowsFlames && _embers.particleCount == 0)
                PutOut();
        }

        private void OnDestroy()
        {
            PutOut();
            if (_emberMaterial != null) Destroy(_emberMaterial);
        }

        private void FindFires(Vector3 focus, in AtmosRenderContext.Snapshot snapshot)
        {
            int width = (int)snapshot.AtlasBounds.z;
            int height = (int)snapshot.AtlasBounds.w;
            int middleX = Mathf.RoundToInt(focus.x - snapshot.AtlasBounds.x);
            int middleZ = Mathf.RoundToInt(focus.z - snapshot.AtlasBounds.y);
            for (int z = Mathf.Max(0, middleZ - Reach); z <= Mathf.Min(height - 1, middleZ + Reach); z++)
            {
                for (int x = Mathf.Max(0, middleX - Reach); x <= Mathf.Min(width - 1, middleX + Reach); x++)
                {
                    float fire = snapshot.FireData[z * width + x];
                    if (fire <= LeastFire)
                        continue;

                    Tile tile = new(snapshot.AtlasBounds.x + x, snapshot.AtlasBounds.y + z, Mathf.InverseLerp(LeastFire, FullFire, fire));
                    _burning.Add(tile);
                    Vector2Int block = new(Mathf.FloorToInt(tile.X / LightBlock), Mathf.FloorToInt(tile.Z / LightBlock));
                    _blocks.TryGetValue(block, out Vector4 sum);
                    float weight = tile.Strength + 0.05f;
                    _blocks[block] = sum + new Vector4(tile.X * weight, tile.Z * weight, weight, 0f);
                }
            }
        }

        /// <summary>Sparks fly off the burning tiles.</summary>
        /// <returns>The wind over the fire, 1 at full strength.</returns>
        private Vector2 Spark(in AtmosRenderContext.Snapshot snapshot, float seconds)
        {
            Vector2 sum = default;
            foreach (Tile tile in _burning)
            {
                Vector2 flow = AtmosCellVisualEncoding.VisualFlow(
                    AtmosCellVisualEncoding.SampleFlow(snapshot.FlowData, snapshot.AtlasBounds, tile.X, tile.Z));
                sum += flow;
                if (Random.value < seconds * EmbersPerTile * tile.Strength)
                    FlameParticleStyle.EmitEmber(_embers, Somewhere(tile), new Vector3(flow.x, 0f, flow.y) * WindMetresPerSecond);
            }

            return sum / _burning.Count;
        }

        private static Vector3 Somewhere(Tile tile) =>
            new(tile.X + Random.Range(-0.5f, 0.5f), 0.35f, tile.Z + Random.Range(-0.5f, 0.5f));

        /// <summary>Fades each burning block's light toward its fire; false once every light is out.</summary>
        private bool Shine(float seconds)
        {
            foreach (KeyValuePair<Vector2Int, Vector4> block in _blocks)
            {
                if (_lit.Count >= MostLights || _lit.ContainsKey(block.Key))
                    continue;

                Light light = _spare.Count > 0 ? _spare.Pop() : MakeLight();
                light.enabled = true;
                light.intensity = 0f;
                _lit[block.Key] = light;
            }

            _dark.Clear();
            foreach (KeyValuePair<Vector2Int, Light> pair in _lit)
            {
                Light light = pair.Value;
                float target = 0f;
                if (_blocks.TryGetValue(pair.Key, out Vector4 sum))
                {
                    float flicker = 0.85f + Mathf.PerlinNoise(Time.time * 7f, pair.Key.x * 0.37f + pair.Key.y * 0.73f) * 0.3f;
                    target = LightIntensity * Mathf.Clamp01(sum.z / LightBlock) * flicker;
                    light.transform.position = new Vector3(sum.x / sum.z, 1.1f, sum.y / sum.z);
                }

                light.intensity = Mathf.MoveTowards(light.intensity, target, LightFadePerSecond * LightIntensity * seconds);
                if (target <= 0f && light.intensity <= 0f)
                    _dark.Add(pair.Key);
            }

            foreach (Vector2Int block in _dark)
            {
                _lit[block].enabled = false;
                _spare.Push(_lit[block]);
                _lit.Remove(block);
            }

            return _lit.Count > 0;
        }

        /// <summary>Made in the active scene, not under this view on the network hub: a scene unload may take it, and the next fire remakes it.</summary>
        private void EnsureHost()
        {
            if (_host != null)
                return;

            _lit.Clear();
            _spare.Clear();
            _host = new GameObject("Atmos flames");
            _flames = FlameBed.Create(_host.transform, "Flames", CloudHeat);
            _embers = FlameParticleStyle.CreateEmbers(_host.transform, "Embers", _emberMaterial, 256);
        }

        private void PutOut()
        {
            _lit.Clear();
            _spare.Clear();
            if (_host != null)
                _host.Dispose(true);
            _host = null;
        }

        private Light MakeLight()
        {
            GameObject host = new("Firelight");
            host.transform.SetParent(_host.transform, false);
            Light light = host.AddComponent<Light>();
            light.color = LightColour;
            light.range = LightRange;
            light.shadows = LightShadows.None;
            return light;
        }
    }
}
