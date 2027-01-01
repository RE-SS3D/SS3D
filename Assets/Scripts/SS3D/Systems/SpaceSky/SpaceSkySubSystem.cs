using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Rounds;
using SS3D.Systems.Screens;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SS3D.Systems.SpaceSky
{
    /// <summary>
    /// Client side of the space sky (rendering-lighting.md §9). Rolls the round's sky from a seed every client already
    /// shares (<see cref="SpaceSkyRecipe.RoundSeed"/>: server start time and round number), so nothing new is networked;
    /// draws it as the Game scene's skybox; and lights what is open to space on the station through
    /// <see cref="SpaceLightGlobals"/>, rebuilding the exposure field (<see cref="SpaceExposureBuilder"/>) a few times a
    /// second at most while the tilemap changes. Not created on a dedicated server, which draws nothing.
    /// </summary>
    [ProcessScoped("sky rendering built once per process")]
    public sealed class SpaceSkySubSystem : SubSystem
    {
        private const string GameSceneName = "Game";

        /// <summary>A blast or a joining client changes thousands of tiles; rebuild at most this often.</summary>
        private const float RebuildInterval = 0.3f;

        private readonly SpaceExposureField _field = new();
        private readonly SpaceExposureBuilder _builder = new();
        private Material _material;
        private Texture2D _exposure;
        private SpaceSkyLook _look;
        private bool _hasLook;
        private bool _lookDirty;
        private int? _previewSeed;
        private SpaceBodyKind? _previewBody;
        private bool _gameSceneActive;
        private bool _lightPublished;
        private TileMap _builtMap;
        private int _builtVersion = -1;
        private int _builtLayout = -1;
        private float _nextRebuild;

        /// <summary>The sky being drawn.</summary>
        public SpaceSkyLook Look => _look;

        /// <summary>True while the console's <c>sky</c> command shows another sky than the round's.</summary>
        public bool IsPreviewing => _previewSeed.HasValue || _previewBody.HasValue;

        /// <summary>
        /// Shows another sky on this client only, until <see cref="EndPreview"/>: a seed (null for a random one) and
        /// optionally a forced body. Returns its description.
        /// </summary>
        public string Preview(int? seed, SpaceBodyKind? body)
        {
            _previewSeed = seed ?? Random.Range(int.MinValue, int.MaxValue);
            _previewBody = body;
            Roll(_previewSeed.Value);
            return _look.Description;
        }

        /// <summary>Back to the round's own sky.</summary>
        public string EndPreview()
        {
            _previewSeed = null;
            _previewBody = null;
            Roll(CurrentRoundSeed());
            return _look.Description;
        }

        /// <summary>
        /// Shows hyperspace outside instead of the round's sky, on this client: 0 not at all, 1 altogether.
        /// <paramref name="heading"/> is the way the shuttle flies.
        /// </summary>
        public void ShowHyperspace(float amount, Vector3 heading)
        {
            if (_material != null)
            {
                SpaceSkyMaterial.SetHyperspace(_material, amount, heading);
            }
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _material = SpaceSkyMaterial.Create();
            _gameSceneActive = SceneManager.GetActiveScene().name == GameSceneName;
            SceneManager.activeSceneChanged += HandleActiveSceneChanged;
            SpaceSkySettings.Changed += HandleSettingsChanged;
        }

        protected override void OnDestroyed()
        {
            SceneManager.activeSceneChanged -= HandleActiveSceneChanged;
            SpaceSkySettings.Changed -= HandleSettingsChanged;
            SpaceLightGlobals.Clear();
            if (_material != null)
            {
                Destroy(_material);
            }

            if (_exposure != null)
            {
                Destroy(_exposure);
            }

            base.OnDestroyed();
        }

        private void Update()
        {
            int seed = _previewSeed ?? CurrentRoundSeed();
            if (!_hasLook || _lookDirty || seed != _look.Seed)
            {
                Roll(seed);
            }

            if (_gameSceneActive && _material != null && RenderSettings.skybox != _material)
            {
                RenderSettings.skybox = _material;
            }

            TileMap map = SubSystems.TryGet(out TileSubSystem tiles) ? tiles.CurrentMap : null;
            UpdateEmptyWorld(map);
            UpdateExposure(tiles, map);
        }

        /// <summary>
        /// Between rounds no station is loaded and the lobby covers a view of nothing but sky, drawn over the whole screen
        /// and then blurred. It cost an integrated GPU 25 ms a frame, so the sky goes plain and the camera skips occlusion.
        /// </summary>
        private void UpdateEmptyWorld(TileMap map)
        {
            RoundState round = SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.CurrentRoundState : RoundState.Stopped;
            bool hasCamera = SubSystems.TryGet(out PlayerCameraSubSystem playerCamera);
            bool empty = EmptyWorldRule.IsEmpty(round, map?.ChunkCount ?? 0, hasCamera && playerCamera.HasBody);
            if (_material != null)
            {
                SpaceSkyMaterial.SetPlain(_material, empty && !IsPreviewing);
            }

            if (hasCamera)
            {
                playerCamera.SetWorldEmpty(empty);
            }
        }

        private void HandleActiveSceneChanged(Scene previous, Scene next)
        {
            _gameSceneActive = next.name == GameSceneName;
        }

        private void HandleSettingsChanged()
        {
            _lookDirty = true;
            _builtVersion = -1;
            _builtLayout = -1;
        }

        private static int CurrentRoundSeed()
        {
            int roundId = SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.RoundId : 0;
            long started = SubSystems.TryGet(out ServerSettingsService settings) ? settings.ServerStarted.ToUnixTimeSeconds() : 0;
            return SpaceSkyRecipe.RoundSeed(started, roundId);
        }

        private void Roll(int seed)
        {
            _look = SpaceSkyRecipe.Roll(seed, SpaceSkySettings.Current, _previewBody);
            _hasLook = true;
            _lookDirty = false;
            if (_material != null)
            {
                SpaceSkyMaterial.Apply(_material, _look);
            }

            Publish();
        }

        private void UpdateExposure(TileSubSystem tiles, TileMap map)
        {
            if (map == null)
            {
                ClearLight();
                return;
            }

            int layout = tiles.Maps.Chart.Version;
            int version = tiles.Maps.StructureVersion;
            bool changed = map != _builtMap || version != _builtVersion || layout != _builtLayout;
            if (!changed || Time.unscaledTime < _nextRebuild)
            {
                return;
            }

            SpaceSkyTuning tuning = SpaceSkySettings.Current;
            _builder.Fill(tiles.Maps, _field, tuning.SpillRange, tuning.SpillFalloff);
            Upload();
            _builtMap = map;
            _builtVersion = version;
            _builtLayout = layout;
            _nextRebuild = Time.unscaledTime + RebuildInterval;
            Publish();
        }

        private void Upload()
        {
            if (_exposure == null || _exposure.width != _field.Width || _exposure.height != _field.Height)
            {
                if (_exposure != null)
                {
                    Destroy(_exposure);
                }

                _exposure = new Texture2D(_field.Width, _field.Height, TextureFormat.R8, false, true)
                {
                    name = "Space Exposure",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.DontSave,
                };
            }

            _exposure.SetPixelData(_field.Values, 0);
            _exposure.Apply(false, false);
        }

        private void Publish()
        {
            if (!_hasLook || _exposure == null || _builtMap == null)
            {
                return;
            }

            SpaceLightGlobals.Publish(_look, SpaceSkySettings.Current, _exposure, _field);
            _lightPublished = true;
        }

        private void ClearLight()
        {
            _builtMap = null;
            _builtVersion = -1;
            _builtLayout = -1;
            if (!_lightPublished)
            {
                return;
            }

            SpaceLightGlobals.Clear();
            _lightPublished = false;
        }
    }
}
