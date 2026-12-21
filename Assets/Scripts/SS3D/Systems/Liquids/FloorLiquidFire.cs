#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using Coimbra;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Burning liquid on the floor, on clients (<see cref="FloorLiquidHeat"/>): napalm's flames, smoke and embers over each
    /// burning tile's pool (<see cref="FlameParticleStyle"/>), a flickering light over the first few, the burn's roar from the
    /// nearest. The scorch it leaves is atmos's, charred on the server, so every client sees it (<c>FloorLiquidHazards</c>).
    /// </summary>
    internal sealed class FloorLiquidFire : MonoBehaviour
    {
        private const int MostLights = 8;

        // Tongues a second over a tile burning at its strongest, and at its weakest as a share of that.
        private const float TonguesPerSecond = 70f;
        private const float WeakTongues = 0.15f;

        [RoundScoped]
        private static readonly CellMap<Fire> Fires = new();

        [RoundScoped]
        private static readonly List<TileCoord> Out = new();

        private static FloorLiquidFire Instance;
        private static Material FlameMaterial;
        private static Material SmokeMaterial;
        private static Material EmberMaterial;
        private static AudioSource Roar;

        private readonly List<Light> _lights = new();
        private ParticleSystem _flame;
        private ParticleSystem _smoke;
        private ParticleSystem _embers;

        private sealed class Fire
        {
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
                fire.Centre = new Vector3(tile.Tile.Grid.x + centre.x, tile.FloorY, tile.Tile.Grid.y + centre.y);
                fire.Reach = Mathf.Clamp(FloorLiquidMound.Reach(catalog, tile.Litres, thickness), 0.2f, 0.6f);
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
            if (FlameMaterial != null)
            {
                return true;
            }

            FlameMaterial = FlameParticleStyle.CreateMaterial(FlameParticleStyle.Kind.Tongue, 2.4f, 0.25f);
            if (FlameMaterial == null)
            {
                return false;
            }

            SmokeMaterial = FlameParticleStyle.CreateMaterial(FlameParticleStyle.Kind.Smoke, 1f, 1f);
            EmberMaterial = FlameParticleStyle.CreateMaterial(FlameParticleStyle.Kind.Ember, 4f, 0f);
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
            // Tongues stay white in the vertex colour: the shader's heat ramp does the colouring and cooling.
            _flame = FlameParticleStyle.Create(transform, "LiquidFlame", FlameMaterial, 512, FlameParticleStyle.Kind.Tongue,
                FlameParticleStyle.Fade(Color.white, new Color(1f, 0.8f, 0.7f), 1f, 0.1f),
                AnimationCurve.EaseInOut(0f, 0.7f, 1f, 0.35f), 0.35f);
            _smoke = FlameParticleStyle.Create(transform, "LiquidSmoke", SmokeMaterial, 128, FlameParticleStyle.Kind.Smoke,
                FlameParticleStyle.Fade(new Color(0.09f, 0.08f, 0.07f), new Color(0.05f, 0.05f, 0.05f), 0.35f, 0.25f),
                AnimationCurve.Linear(0f, 0.5f, 1f, 1.8f), 0.4f);
            _embers = FlameParticleStyle.Create(transform, "LiquidEmbers", EmberMaterial, 96, FlameParticleStyle.Kind.Ember,
                FlameParticleStyle.Fade(Color.white, Color.white, 1f, 0.05f),
                AnimationCurve.Linear(0f, 1f, 1f, 0.4f), 1.2f);
            _flame.Play();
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
                    Light light = LightAt(lit++);
                    light.transform.position = fire.Centre + Vector3.up * 0.45f;
                    light.intensity = (0.75f + Mathf.PerlinNoise(now * 9f, pair.Key.Grid.x * 0.37f + pair.Key.Grid.y * 0.73f) * 0.35f)
                                      * Mathf.Lerp(0.5f, 1f, fire.Strength);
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

            if (Fires.Count == 0)
            {
                Instance = null;
                StopRoar();
                gameObject.Dispose(true);
            }
        }

        private void Emit(Fire fire, float dt)
        {
            fire.Credit += dt * TonguesPerSecond * Mathf.Lerp(WeakTongues, 1f, fire.Strength);
            int count = Mathf.FloorToInt(fire.Credit);
            fire.Credit -= count;
            for (int i = 0; i < count; i++)
            {
                Vector2 disk = Random.insideUnitCircle * fire.Reach;

                // Tall tongues in the middle of the pool, low licks at its rim.
                float middle = 1f - disk.magnitude / fire.Reach;
                Vector2 extent = new(Random.Range(0.34f, 0.55f), Random.Range(0.45f, 0.8f) * (0.55f + middle * 0.8f) * Mathf.Lerp(0.7f, 1f, fire.Strength));
                Vector3 baseline = fire.Centre + new Vector3(disk.x, 0.04f, disk.y);
                _flame.Emit(new ParticleSystem.EmitParams
                {
                    position = baseline + Vector3.up * (extent.y * 0.4f),
                    velocity = Vector3.up * Random.Range(0.6f, 1.1f),
                    startLifetime = Random.Range(0.45f, 0.8f),
                    startSize3D = new Vector3(extent.x, extent.y, 1f),
                    rotation = Random.Range(-12f, 12f),
                    startColor = Color.white,
                }, 1);
                if (Random.value < 0.1f)
                {
                    _smoke.Emit(new ParticleSystem.EmitParams
                    {
                        position = baseline + Vector3.up * (0.5f + Random.value * 0.3f),
                        velocity = Vector3.up * Random.Range(0.4f, 0.7f),
                        startLifetime = Random.Range(1.2f, 1.8f),
                        startSize = Random.Range(0.45f, 0.7f),
                        rotation = Random.Range(0f, 360f),
                        startColor = Color.white,
                    }, 1);
                }

                if (Random.value < 0.08f)
                {
                    _embers.Emit(new ParticleSystem.EmitParams
                    {
                        position = baseline + Vector3.up * 0.2f,
                        velocity = Vector3.up * Random.Range(1f, 2f) + Random.insideUnitSphere * 0.4f,
                        startLifetime = Random.Range(0.8f, 1.5f),
                        startSize = Random.Range(0.025f, 0.05f),
                        startColor = Color.white,
                    }, 1);
                }
            }
        }

        private Light LightAt(int index)
        {
            while (_lights.Count <= index)
            {
                GameObject host = new("LiquidFireLight");
                host.transform.SetParent(transform, false);
                Light light = host.AddComponent<Light>();
                light.color = new Color(1f, 0.36f, 0.06f);
                light.shadows = LightShadows.None;
                light.range = 2.2f;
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
            FlameMaterial = null;
            SmokeMaterial = null;
            EmberMaterial = null;
            return 0;
        }
    }
}
