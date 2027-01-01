#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using Coimbra;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Rendering.URP;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Burning liquid on the floor, on clients (<see cref="FloorLiquidHeat"/>): one fire over all the burning pools
    /// (<see cref="FlameBed"/>), smoke and embers from each, a flickering light over the first few, the burn's roar from the
    /// nearest. The scorch it leaves is atmos's, charred on the server, so every client sees it (<c>FloorLiquidHazards</c>).
    /// </summary>
    internal sealed class FloorLiquidFire : MonoBehaviour
    {
        private const int MostLights = 8;

        // Puffs of smoke a second over a tile burning at its strongest, and at its weakest as a share of that.
        private const float PuffsPerSecond = 3f;
        private const float WeakPuffs = 0.35f;

        [RoundScoped]
        private static readonly CellMap<Fire> Fires = new();

        [RoundScoped]
        private static readonly List<TileCoord> Out = new();

        private static FloorLiquidFire Instance;
        private static Material SmokeMaterial;
        private static Material EmberMaterial;
        private static AudioSource Roar;

        private readonly List<Light> _lights = new();
        private FlameBed _flame;
        private ParticleSystem _smoke;
        private ParticleSystem _embers;

        private sealed class Fire
        {
            // On the liquid's surface: flames stand on it, however deep it is.
            public Vector3 Centre;
            public float Reach;
            public float Strength;
            public float Alight;
            public float Credit;
            public bool IsOut;
        }

        /// <summary>The tiles the server sent: those that burn get flames, and those that stopped lose them.</summary>
        public static void Sync(FloorLiquidTileSnapshot[] changes)
        {
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            if (!FloorLiquidView.IsSupported || catalog == null || kinds == null)
            {
                return;
            }

            foreach (FloorLiquidTileSnapshot tile in changes)
            {
                if (tile.Burning == 0 || tile.Litres <= 0f)
                {
                    if (Fires.TryGetValue(tile.Tile, out Fire burnt))
                    {
                        burnt.IsOut = true;
                    }

                    continue;
                }

                if (!Fires.TryGetValue(tile.Tile, out Fire fire) || fire.IsOut)
                {
                    fire = new Fire();
                    Fires[tile.Tile] = fire;
                }

                float thickness = FloorLiquidLook.Of(kinds, tile.GetMix(), 0f).Thickness;
                Vector2 entry = new(tile.EntryX / 254f, tile.EntryZ / 254f);
                Vector2 centre = FloorLiquidMound.Centre(catalog, entry, tile.Litres, thickness, 0f);
                fire.Centre = new Vector3(tile.Tile.Grid.x + centre.x, tile.FloorY + FloorLiquidMound.Level(catalog, tile.Litres, thickness),
                    tile.Tile.Grid.y + centre.y);
                fire.Reach = Mathf.Clamp(FloorLiquidMound.Reach(catalog, tile.Litres, thickness), 0.2f, 0.7f);
                fire.Strength = tile.Burning / 255f;
            }

            if (Fires.Count > 0 && Instance == null && EnsureMaterials())
            {
                GameObject host = new(nameof(FloorLiquidFire)) { hideFlags = HideFlags.HideInHierarchy };
                SessionScope.KeepAcrossScenes(host, typeof(FloorLiquidFire));
                Instance = host.AddComponent<FloorLiquidFire>();
            }
        }

        /// <summary>Puts every fire out: the client left, or the floors were cleared.</summary>
        public static void Clear()
        {
            Fires.Clear();
            StopRoar();
            if (Instance != null)
            {
                Instance.gameObject.Dispose(true);
                Instance = null;
            }
        }

        private static bool EnsureMaterials()
        {
            if (SmokeMaterial != null)
            {
                return true;
            }

            SmokeMaterial = FlameParticleStyle.CreateMaterial(FlameParticleStyle.Kind.Smoke);
            if (SmokeMaterial == null)
            {
                return false;
            }

            EmberMaterial = FlameParticleStyle.CreateMaterial(FlameParticleStyle.Kind.Ember, 3f);
            return true;
        }

        private static void StopRoar()
        {
            if (Roar != null)
            {
                Roar.Stop();
                Roar.loop = false;
                Roar = null;
            }
        }

        private void Awake()
        {
            _flame = FlameBed.Create(transform, "LiquidFlame", 0f);
            _smoke = FlameParticleStyle.Create(transform, "LiquidSmoke", SmokeMaterial, 128, FlameParticleStyle.Kind.Smoke,
                FlameParticleStyle.Fade(new Color(0.09f, 0.08f, 0.07f), new Color(0.05f, 0.05f, 0.05f), 0.35f, 0.25f),
                AnimationCurve.Linear(0f, 0.5f, 1f, 1.8f), 0.4f);
            _embers = FlameParticleStyle.CreateEmbers(transform, "LiquidEmbers", EmberMaterial, 96);
            _smoke.Play();
            _embers.Play();
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            float now = Time.time;
            int lit = 0;
            Out.Clear();
            Fire nearest = null;
            float best = 225f;
            bool hasListener = AudioSourceOcclusion.TryGetListenerPosition(out Vector3 listener);
            foreach (KeyValuePair<TileCoord, Fire> pair in Fires)
            {
                Fire fire = pair.Value;
                if (fire.IsOut)
                {
                    Out.Add(pair.Key);
                    continue;
                }

                fire.Alight += dt;
                Emit(fire, dt);
                if (lit < MostLights)
                {
                    Illuminate(LightAt(lit++), fire.Centre + Vector3.up * FloorLiquidFloat.Hover, fire.Strength, now,
                        pair.Key.Grid.x * 0.37f + pair.Key.Grid.y * 0.73f);
                }

                float distance = hasListener ? (fire.Centre - listener).sqrMagnitude : float.MaxValue;
                if (distance < best)
                {
                    best = distance;
                    nearest = fire;
                }
            }

            for (int i = lit; i < _lights.Count; i++)
            {
                _lights[i].enabled = false;
            }

            foreach (TileCoord tile in Out)
            {
                Fires.Remove(tile);
            }

            if (nearest == null)
            {
                StopRoar();
            }
            else
            {
                if (Roar == null && SubSystems.TryGet(out AudioSubSystem audio))
                {
                    Roar = audio.PlayAudioSourceLocal(AudioType.Sfx, CombatAudioTrackIds.FlameJet, nearest.Centre, null, true, 0.25f, 0.85f, 1f, 15f);
                }

                if (Roar != null)
                {
                    Roar.transform.position = nearest.Centre;
                }
            }

            Blaze(nearest, listener, Time.deltaTime);
            if (Fires.Count == 0 && (_flame == null || !_flame.IsLit))
            {
                Instance = null;
                StopRoar();
                gameObject.Dispose(true);
            }
        }

        /// <summary>Hands the burning pools to the one fire drawn over them all.</summary>
        private void Blaze(Fire nearest, Vector3 listener, float seconds)
        {
            Vector3 focus = AtmosRenderContext.TryGetRequest(out AtmosRenderContext.Request request)
                ? request.GroundFocus()
                : nearest?.Centre ?? listener;
            if (_flame == null || !_flame.TryRestart(focus, seconds))
            {
                return;
            }

            // Without gravity the pools hover, and burn up there.
            Vector3 hover = Vector3.up * FloorLiquidFloat.Hover;
            foreach (KeyValuePair<TileCoord, Fire> pair in Fires)
            {
                Fire fire = pair.Value;
                _flame.Burn(fire.Centre + hover, fire.Reach, Mathf.Lerp(0.3f, 0.8f, fire.Strength));
            }

            _flame.Show(Vector2.zero);
        }

        private void Emit(Fire fire, float dt)
        {
            fire.Credit += dt * PuffsPerSecond * Mathf.Lerp(WeakPuffs, 1f, fire.Strength);
            int count = Mathf.FloorToInt(fire.Credit);
            fire.Credit -= count;
            for (int i = 0; i < count; i++)
            {
                Vector2 disk = Random.insideUnitCircle * (fire.Reach * 0.7f);
                Vector3 baseline = fire.Centre + new Vector3(disk.x, 0.04f + FloorLiquidFloat.Hover, disk.y);
                _smoke.Emit(new ParticleSystem.EmitParams
                {
                    position = baseline + Vector3.up * (0.5f + Random.value * 0.3f),
                    velocity = Vector3.up * Random.Range(0.4f, 0.7f),
                    startLifetime = Random.Range(1.2f, 1.8f),
                    startSize = Random.Range(0.45f, 0.7f),
                    rotation = Random.Range(0f, 360f),
                    startColor = Color.white,
                }, 1);

                if (Random.value < 0.8f)
                {
                    FlameParticleStyle.EmitEmber(_embers, baseline + Vector3.up * 0.2f, Vector3.zero);
                }
            }
        }

        private static void Illuminate(Light light, Vector3 centre, float strength, float time, float phase)
        {
            light.transform.position = centre + Vector3.up * 0.7f;
            float flicker = Mathf.PerlinNoise(time * 9f, phase);
            light.intensity = (0.85f + flicker * 0.4f) * Mathf.Lerp(0.5f, 1.35f, strength);
        }

        private Light LightAt(int index)
        {
            while (_lights.Count <= index)
            {
                GameObject host = new("LiquidFireLight");
                host.transform.SetParent(transform, false);
                Light light = host.AddComponent<Light>();
                light.color = new Color(1f, 0.48f, 0.14f);
                light.shadows = LightShadows.None;
                light.range = 2.85f;
                _lights.Add(light);
            }

            Light chosen = _lights[index];
            chosen.enabled = true;
            return chosen;
        }

        /// <summary>Flames go with the liquid they burn: FloorLiquidView's reset clears them too and reports what it found.</summary>
        [SessionReset(StateScope.Round)]
        private static int ClearRound()
        {
            Clear();
            Out.Clear();
            return 0;
        }

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            Fires.Clear();
            Instance = null;
            Roar = null;
            SmokeMaterial = null;
            EmberMaterial = null;
            return 0;
        }
    }
}
