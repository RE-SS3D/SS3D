using System;
using Coimbra;
using SS3D.Systems.Entities;
using SS3D.Systems.Liquids;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// What a client sees of a squeeze of a spray bottle: thin streaks in the liquid's colour arc out of the nozzle and come down
    /// spread over every tile it reaches, and cleaner lies there wet for a moment as it cleans (<see cref="LiquidSheet"/>).
    /// The owner's picture, 2026-12-23. As cleaner lands it washes a gib's blood off who and what is there, which only a client knows of.
    /// </summary>
    public sealed class SprayPuffView : MonoBehaviour
    {
        // Streaks for a tile, and for the only tile of a squeeze.
        private const int StreaksPerTile = 11;
        private const int StreaksOnOne = 20;

        /// <summary>Metres from a tile's middle its streaks come down, each way.</summary>
        private const float Scatter = 0.42f;

        /// <summary>Metres across a streak, thinnest and thickest, and how many times as long it is.</summary>
        private static readonly Vector2 StreakSize = new(0.014f, 0.026f);
        private const float StreakLength = 11f;

        private Streak[] _streaks;
        private int _nextStreak;
        private ParticleSystem _emitter;
        private LiquidSheet _sheet;
        private Vector2Int[] _tiles;
        private float[] _lands;
        private int _nextTile;
        private float _floor;
        private Entity _spared;
        private bool _cleans;
        private float _age;
        private float _gone;

        private struct Streak
        {
            public float Leaves;
            public Vector3 Velocity;
            public float Flies;
        }

        /// <summary>
        /// A squeeze out of <paramref name="nozzle"/>, measured from <paramref name="puff"/> (x and z, the server's), onto
        /// <paramref name="tiles"/>; onto <paramref name="wall"/> instead of the floor when it is given.
        /// </summary>
        public static void Play(Vector3 nozzle, Vector2 puff, float floor, Vector2Int[] tiles, Vector3? wall, Color colour, bool cleans, Entity spared)
        {
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            if (tiles == null || tiles.Length == 0 || catalog == null || catalog.Material == null || catalog.DropMaterial == null
                || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                return;
            }

            SprayPuffView view = new GameObject(nameof(SprayPuffView)).AddComponent<SprayPuffView>();
            view.transform.position = nozzle;
            view._tiles = tiles;
            view._floor = floor;
            view._spared = spared;
            view._cleans = cleans;
            view._lands = Array.ConvertAll(tiles, tile => SprayBottleRules.LandsAfter(puff, tile));
            view._gone = view._lands[^1] + SprayBottleRules.JetSeconds + 0.2f;
            view.Aim(nozzle, wall);
            view.CreateEmitter(catalog.DropMaterial, colour);
            if (cleans)
            {
                view._sheet = new LiquidSheet(catalog.Material, WetLook(colour), floor, tiles, view._lands, null);
                view._gone = Mathf.Max(view._gone, view._sheet.Gone);
            }
        }

        private void Update()
        {
            _age += Time.deltaTime;
            for (; _nextStreak < _streaks.Length && _streaks[_nextStreak].Leaves <= _age; _nextStreak++)
            {
                Streak streak = _streaks[_nextStreak];
                _emitter.Emit(new ParticleSystem.EmitParams
                {
                    position = transform.position + (Random.insideUnitSphere * 0.012f),
                    velocity = streak.Velocity,
                    startLifetime = streak.Flies,
                    startSize = Random.Range(StreakSize.x, StreakSize.y),
                    applyShapeToPosition = false,
                }, 1);
            }

            for (; _cleans && _nextTile < _tiles.Length && _lands[_nextTile] <= _age; _nextTile++)
            {
                CleanerWash.WashTile(new TileCoord(TileMapRegistry.StationId, _tiles[_nextTile]), _floor, CleanerWash.SprayHeight, false, _spared);
            }

            if (_age >= _gone)
            {
                gameObject.Dispose(true);
                return;
            }

            _sheet?.Draw(_age, default);
        }

        private void OnDestroy() => _sheet?.Dispose();

        // Its colour on the floor: a film of it, paler where it is thin.
        private static LiquidSheet.Look WetLook(Color colour)
        {
            colour.a = 1f;
            Color between = Color.Lerp(colour, Color.white, 0.1f);
            Color blob = Color.Lerp(colour, Color.white, 0.35f);
            Color thin = Color.Lerp(colour, Color.white, 0.5f);
            between.a = 0.6f;
            blob.a = 0.75f;
            thin.a = 0.4f;
            return new LiquidSheet.Look
            {
                Between = between,
                Blob = blob,
                Thin = thin,
                Depth = 0.005f,
                BlobDepth = 0.012f,
                GrowSeconds = 0.18f,
                LifeSeconds = 1.3f,
                FadeSeconds = 0.8f,
            };
        }

        // Where each streak comes down, when it leaves and how fast: the throw that gets it there on time.
        private void Aim(Vector3 nozzle, Vector3? wall)
        {
            int each = _tiles.Length == 1 ? StreaksOnOne : StreaksPerTile;
            _streaks = new Streak[each * _tiles.Length];
            for (int i = 0; i < _streaks.Length; i++)
            {
                int tile = i / each;
                Vector3 to = wall.HasValue
                    ? wall.Value + (Random.insideUnitSphere * 0.25f)
                    : new Vector3(_tiles[tile].x + Random.Range(-Scatter, Scatter), _floor, _tiles[tile].y + Random.Range(-Scatter, Scatter));
                float flies = _lands[tile] * Random.Range(0.92f, 1.08f);
                _streaks[i] = new Streak
                {
                    Leaves = Random.Range(0f, SprayBottleRules.JetSeconds),
                    Velocity = ((to - nozzle) / flies) - (Physics.gravity * (0.5f * flies)),
                    Flies = flies,
                };
            }

            Array.Sort(_streaks, (a, b) => a.Leaves.CompareTo(b.Leaves));
        }

        private void CreateEmitter(Material material, Color colour)
        {
            _emitter = gameObject.AddComponent<ParticleSystem>();
            _emitter.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = _emitter.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 1f;
            main.startSpeed = 0f;
            main.startColor = colour;
            main.maxParticles = _streaks.Length;
            ParticleSystem.EmissionModule emission = _emitter.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = _emitter.shape;
            shape.enabled = false;

            // The length trails behind: a streak starts as a dot and grows as it flies, or it would reach back past the nozzle.
            ParticleSystem.SizeOverLifetimeModule size = _emitter.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(0.2f, 1f), new Keyframe(1f, 1f)));

            ParticleSystemRenderer streaks = GetComponent<ParticleSystemRenderer>();
            streaks.renderMode = ParticleSystemRenderMode.Stretch;
            streaks.velocityScale = 0f;
            streaks.lengthScale = StreakLength;
            streaks.sharedMaterial = material;
            streaks.shadowCastingMode = ShadowCastingMode.Off;
            streaks.receiveShadows = false;
            _emitter.Play();
        }
    }
}
