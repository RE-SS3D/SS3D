#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using FishNet;
using SS3D.Attributes;
using Unity.Collections;
using Unity.Jobs;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Events;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using SS3D.Rendering.URP;
using Coimbra;
using Coimbra.Services.Events;

namespace SS3D.Systems.Vision
{
    /// <summary>Whether the client field of view is drawn (systems/fov.md State).</summary>
    public enum VisionState
    {
        /// <summary>No living body to see from (ghost, lobby, server), or not set up yet.</summary>
        Off,

        /// <summary>A meta view (the map editor) has the screen; everything shows.</summary>
        Suppressed,

        /// <summary>The mask is drawn from the local body's eyes.</summary>
        Active,
    }

    /// <summary>What decides what is in sight (systems/fov.md Rooms).</summary>
    public enum VisionMode
    {
        /// <summary>
        /// Lit only where the eye has a line over the tiles; the rest is black (<see cref="OutOfSightBrightness"/>).
        /// </summary>
        TileSight,

        /// <summary>The room you stand in and what is open to it, all of it lit.</summary>
        Rooms,

        /// <summary>Rays from the eyes: what is round a corner is hidden.</summary>
        LineOfSight,
    }

    /// <summary>
    /// Client-side field of view (fov.md; map: systems/fov.md). In the two tile modes each frame works out each
    /// tile's state (<see cref="VisionRooms"/>) and keeps <c>_VisionField</c> up with it (<see cref="VisionField"/>). Those are
    /// tiles of the map the body stands on, so aboard a shuttle the picture flies and turns with the deck. In
    /// <see cref="VisionMode.LineOfSight"/> it casts one batch of level rays
    /// from the body's viewpoint projected onto the station's sight plane against the
    /// <see cref="VisionOccluder.LayerName"/> layer, then
    /// writes the hit distances into the polar <c>_VisionMap</c> and the wall tiles they hit into
    /// <c>_VisionTiles</c>. <c>VisionRendererFeature</c> draws the mask from those; <see cref="IsVisible"/>
    /// answers the same question for gameplay. The only owner of the vision state.
    /// </summary>
    [ProcessScoped("vision passes built once per process")]
    public class VisionSubSystem : Core.Behaviours.SubSystem
    {
        // Bootstrapped by SystemsBootstrap (process-wide DDOL). Scene VisionSystem GO must not
        // also exist — dual registration fights SubSystems.Register.

        /// <summary>Slack for rounding between the polar map and a pixel's distance, not a reach into walls.</summary>
        public const float DepthEpsilon = 0.02f;

        /// <summary>Within this radius everything shows, even outside a narrow cone.</summary>
        public const float NearBubble = 1f;

        /// <summary>
        /// Above the deck by this much, a point inside a wall tile a ray hit shows whole (D1); below it,
        /// the floor of that tile keeps the depth test so nothing leaks past a door's leaves.
        /// </summary>
        public const float WallMinHeight = 0.08f;

        private static readonly int VisionMapId = Shader.PropertyToID("_VisionMap");
        private static readonly int VisionMapTexelSizeId = Shader.PropertyToID("_VisionMap_TexelSize");
        private static readonly int VisionTilesId = Shader.PropertyToID("_VisionTiles");
        private static readonly int VisionTileOriginId = Shader.PropertyToID("_VisionTileOrigin");
        private static readonly int WorldToTilesId = Shader.PropertyToID("_VisionWorldToTiles");
        private static readonly int PlayerPosId = Shader.PropertyToID("_PlayerPos");
        private static readonly int PlayerAngleId = Shader.PropertyToID("_PlayerAngle");
        private static readonly int ViewConeWidthId = Shader.PropertyToID("_ViewConeWidth");
        private static readonly int ViewRangeId = Shader.PropertyToID("_ViewRange");
        private static readonly int DepthEpsilonId = Shader.PropertyToID("_VisionDepthEpsilon");
        private static readonly int NearBubbleId = Shader.PropertyToID("_VisionNearBubble");
        private static readonly int WallMinYId = Shader.PropertyToID("_VisionWallMinY");
        private static readonly int RoomsId = Shader.PropertyToID("_VisionRooms");
        private static readonly int ShadeId = Shader.PropertyToID("_VisionShade");
        private static readonly int FieldId = Shader.PropertyToID("_VisionField");
        private static readonly int RoundId = Shader.PropertyToID("_VisionRound");

        private static readonly ProfilerMarker CastMarker = new("Vision.ViewPoints");
        private static readonly ProfilerMarker MapMarker = new("Vision.VisionMap");
        private static readonly ProfilerMarker CullMarker = new("Vision.Cull");
        private static readonly ProfilerMarker RoomsMarker = new("Vision.Rooms");
        private static readonly ProfilerMarker HistoryMarker = new("Vision.History");

        private readonly VisionEntityCuller _culler = new();
        private readonly VisionAids _aids = new();
        private readonly VisionRooms _rooms = new();
        private SightTileKind[] _tileKinds;
        private VisionMode _mode = VisionMode.TileSight;

        /// <summary>How far sight reaches, in metres. Balancing, not design (fov.md §2).</summary>
        public const float ViewRange = 35f;

        /// <summary>Width of sight in degrees: all around (fov.md §2); a narrower cone is out of scope (§9).</summary>
        private const float ViewConeWidth = 360f;

        private const float RaysPerDegree = 3f;

        [SerializeField]
        [Tooltip("Draw the last cast's rays in the Scene view.")]
        private bool _showDebug;

        private NativeArray<Vector3> _viewPoints;

        private Entity _targetEntity;
        private bool _clientVisionInitialized;
        private bool _suppressed;

        private NativeArray<RaycastCommand> _rayCommands;
        private NativeArray<RaycastHit> _rayHits;
        private JobHandle _castHandle;
        private bool _castPending;
        private Vector3 _pendingCenter;
        private float _pendingYaw;

        // Written by VisionHitsJob; copied to the managed arrays IsVisible reads once the cast completes.
        private NativeArray<float> _jobDepths;
        private NativeArray<ushort> _jobDepthUpload;
        private NativeArray<byte> _jobSeenTiles;
        private NativeArray<Vector3> _jobPoints;

        private Texture2D _visionMap;
        private float[] _depths;

        private Texture2D _tileMap;
        private byte[] _seenTiles;
        private readonly SightTileGrid _sightTiles = new();
        private int _tileSize;
        private Vector2Int _pendingTileOrigin;

        private readonly VisionHistory _history = new();


        // The tile views' finer texture, and the tiles it was last written from.
        private Texture2D _fieldMap;
        private byte[] _field;
        private byte[] _fieldTiles;
        private bool _fieldWritten;

        // Pose of the completed cast behind _depths and _seenTiles, for IsVisible between casts.
        private bool _hasCast;
        private Vector3 _castCenter;
        private float _castYaw;
        private Vector2Int _castTileOrigin;

        // The tile modes: the map the grid lies along, and from the world to its coordinates.
        private int _sightMap;
        private Matrix4x4 _worldToTiles = Matrix4x4.identity;

        public VisionState State { get; private set; }

        /// <summary>
        /// Editor only: the toolbar's FOV/FoW toggle turns the field of view off for the whole session, showing
        /// everything as <see cref="VisionState.Suppressed"/> does. It is separate from <see cref="SetSuppressed"/> so
        /// closing the map editor doesn't switch it back on. Static so it holds across Play Modes and is there before
        /// the subsystem is.
        /// </summary>
        public static bool EditorFieldOfViewOff { get; set; }

        /// <summary>
        /// How bright your room is where you have no line of sight, 0 (black: a tile is seen or it isn't) to 1. The
        /// <c>fovshade</c> console command sets it.
        /// </summary>
        public float OutOfSightBrightness { get; set; }

        /// <summary>
        /// Radius, in tiles, that the corners of the tile views' outline are rounded to; 0 leaves them square. The
        /// <c>fovround</c> console command sets it.
        /// </summary>
        public float CornerRadius { get; set; } = 0.45f;

        /// <summary>
        /// Seconds the tile views take to light what comes into sight, from black: short, so it isn't noticed. 0 is at
        /// once. The <c>fovfade</c> console command sets it.
        /// </summary>
        public float FadeSeconds { get; set; } = 0.2f;

        /// <summary>
        /// Seconds what goes out of sight takes to fade, a little longer so it doesn't pop. People, items and wall mounts
        /// stay that long too (<see cref="VisionEntityCuller"/>).
        /// </summary>
        public float HideSeconds { get; set; } = 0.35f;


        /// <summary>
        /// How far round you, in tiles, the tile view also takes sight from, so the view through a doorway is wider and
        /// shadows are shorter; 0 is sight from one point. The <c>fovwide</c> console command sets it.
        /// </summary>
        public float SightSpread { get; set; } = 2f;

        /// <summary>
        /// Within this many tiles of an open door, the tile view shows the whole room behind it, so it doesn't move as
        /// you do; 0 looks through doors in a line instead. The <c>fovdoor</c> console command sets it.
        /// </summary>
        public float DoorRange { get; set; } = 6f;

        /// <summary>Tiles or rays. Client-side and not saved; the <c>fovmode</c> console command sets it.</summary>
        public VisionMode Mode
        {
            get => _mode;
            set
            {
                if (_mode == value)
                    return;

                _castHandle.Complete();
                _castPending = false;
                _hasCast = false;
                _history.Forget();
                _mode = value;
            }
        }

        /// <summary>The living body sight comes from, or null (no body, or a ghost).</summary>
        public Transform Target { get; private set; }

        /// <summary>Rays per cast: one per angular bin of <c>_VisionMap</c>.</summary>
        public int StepCount { get; private set; }

        /// <summary>Ray hit points from the last completed cast (editor gizmo).</summary>
        public NativeArray<Vector3> ViewPoints => _viewPoints;

        public bool ShowDebug => _showDebug;


        /// <summary>World-space origin used for casts and the shader's <c>_PlayerPos</c>.</summary>
        public Vector3 DetectionCenter
        {
            get
            {
                if (Target == null)
                    return Vector3.zero;

                Vector3 center = _targetEntity.ViewPoint != null
                    ? _targetEntity.ViewPoint.transform.position
                    : Target.position;
                // Station sight is planar. Furniture can raise the body above the wall and door blockers.
                center.y = StationBounds.DeckHeight + VisionOccluder.EyeHeight;
                return center;
            }
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            AddHandle(LocalPlayerObjectChanged.AddListener(HandlePlayerObjectChanged));
        }

        protected override void OnEnabled()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                gameObject.Dispose(true);
                return;
            }

            if (InstanceFinder.IsServerOnlyStarted)
                return;

            _clientVisionInitialized = true;
            EnsureBuffers(Mathf.Max(1, Mathf.CeilToInt(ViewConeWidth * RaysPerDegree)));
            RenderPipelineManager.beginContextRendering += HandleBeginContextRendering;
        }

        protected override void OnDisabled()
        {
            RenderPipelineManager.beginContextRendering -= HandleBeginContextRendering;
            _castHandle.Complete();
            _castPending = false;
            SetState(VisionState.Off);
            DisposeBuffers();

            if (_visionMap != null)
                Destroy(_visionMap);
            if (_tileMap != null)
                Destroy(_tileMap);
            if (_fieldMap != null)
                Destroy(_fieldMap);

            _visionMap = null;
            _tileMap = null;
            _fieldMap = null;
            _history.Dispose();
            _clientVisionInitialized = false;
        }

        /// <summary>Pause the field of view for a meta view (the map editor). The caller clears it on exit.</summary>
        public void SetSuppressed(bool suppressed)
        {
            _suppressed = suppressed;
            UpdateState();
        }

        /// <summary>
        /// False when the mask hides <paramref name="worldPoint"/>: the same rule and depths the shader uses
        /// (D1), so gameplay agrees with the screen. Always true with no mask showing: ghosts, the map
        /// editor, and before the first cast.
        /// </summary>
        public bool IsVisible(Vector3 worldPoint)
        {
            if (State != VisionState.Active || !_hasCast)
                return true;

            if (_mode != VisionMode.LineOfSight)
                return VisionRooms.IsVisible(_seenTiles, _tileSize, _castTileOrigin, StationBounds.DeckHeight, _worldToTiles.MultiplyPoint3x4(worldPoint));

            return IsWithinDepths(_depths, StepCount, ViewRange, ViewConeWidth, _castCenter, _castYaw, worldPoint)
                || IsPartOfSeenWall(_seenTiles, _tileSize, _castTileOrigin, StationBounds.DeckHeight, worldPoint);
        }

        /// <summary>Counts up whenever <see cref="IsVisible"/> may answer differently for a point than before.</summary>
        internal int SightChanges { get; private set; }

        /// <summary>
        /// Whether a person, item or wall mount is drawn, or hidden whole because it is out of sight. Always true with no
        /// mask showing, as for <see cref="IsVisible"/>, but never for a body shut away (<see cref="StowRegistry.IsHidden"/>).
        /// For things drawn on top of it, such as the typing dots.
        /// </summary>
        public bool IsShown(Component owner) => !_culler.IsHidden(owner) && !StowRegistry.IsHidden(owner.gameObject);

        /// <summary>
        /// CPU side of the wall rule in <c>VisionRayVisible</c> (D1): a point above the floor inside a tile
        /// a ray hit, given the cast's seen-tile grid (<paramref name="size"/> square, <paramref name="origin"/>
        /// the world tile of entry 0).
        /// </summary>
        public static bool IsPartOfSeenWall(byte[] seenTiles, int size, Vector2Int origin, float floorY, Vector3 worldPoint)
        {
            if (worldPoint.y <= floorY + WallMinHeight)
                return false;

            int x = Mathf.FloorToInt(worldPoint.x + 0.5f) - origin.x;
            int z = Mathf.FloorToInt(worldPoint.z + 0.5f) - origin.y;
            return x >= 0 && z >= 0 && x < size && z < size && seenTiles[x + (z * size)] != 0;
        }

        /// <summary>
        /// Distance the last cast's ray nearest to <paramref name="direction"/> travelled before a sight
        /// blocker, or the view range. For scenarios.
        /// </summary>
        public float DepthAlong(Vector3 direction)
        {
            if (!_hasCast || _mode != VisionMode.LineOfSight)
                return ViewRange;

            float angle = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            float fromConeStart = Mathf.Repeat(angle - _castYaw + (ViewConeWidth * 0.5f), 360f);
            int bin = Mathf.Clamp(Mathf.FloorToInt(fromConeStart / ViewConeWidth * StepCount), 0, StepCount - 1);
            return _depths[bin] * ViewRange;
        }

        /// <summary>
        /// CPU side of the depth test in <c>VisionRayVisible</c> (Vision.hlsl): the bin holding the
        /// point's angle, point-sampled like the shader's map.
        /// </summary>
        public static bool IsWithinDepths(
            float[] depths,
            int count,
            float range,
            float coneWidth,
            Vector3 center,
            float yaw,
            Vector3 worldPoint)
        {
            Vector2 offset = new(worldPoint.x - center.x, worldPoint.z - center.z);
            float distance = offset.magnitude;

            float angle = Mathf.Atan2(offset.x, offset.y) * Mathf.Rad2Deg;
            float fromConeStart = Mathf.Repeat(angle - yaw + (coneWidth * 0.5f), 360f);

            if (fromConeStart >= coneWidth)
                return distance <= NearBubble;

            int bin = Mathf.Clamp(Mathf.FloorToInt(fromConeStart / coneWidth * count), 0, count - 1);
            return distance <= (depths[bin] * range) + DepthEpsilon;
        }

        /// <summary>The tile a ray hit: the one just inside the surface, so a hit on a tile edge lands in the wall, not on the floor in front of it.</summary>
        public static Vector2Int HitTile(Vector3 point, Vector3 normal)
        {
            Vector3 inside = point - (normal * 0.01f);
            return new Vector2Int(Mathf.FloorToInt(inside.x + 0.5f), Mathf.FloorToInt(inside.z + 0.5f));
        }

        private void HandlePlayerObjectChanged(ref EventContext context, in LocalPlayerObjectChanged e)
        {
            _targetEntity = e.PlayerObject != null ? e.PlayerObject.GetComponent<Entity>() : null;
            Target = _targetEntity != null && _targetEntity.HasFieldOfView ? _targetEntity.transform : null;
            UpdateState();
        }

        private void UpdateState()
        {
            if (!_clientVisionInitialized || Target == null)
                SetState(VisionState.Off);
            else
                SetState(_suppressed || EditorFieldOfViewOff ? VisionState.Suppressed : VisionState.Active);
        }

        private void SetState(VisionState state)
        {
            if (state != VisionState.Active)
            {
                if (State == VisionState.Active)
                    _culler.ShowAll();

                _hasCast = false;
                Shader.SetGlobalFloat(ViewRangeId, 0f);
                Shader.SetGlobalTexture(VisionMapId, Texture2D.blackTexture);
            }

            State = state;
            VisionRenderContext.Publish(state == VisionState.Active);
        }

        private void LateUpdate()
        {
            UpdateState();
            if (State != VisionState.Active)
            {
                _castHandle.Complete();
                _castPending = false;
                _history.Forget();
                _aids.Clear();
                return;
            }

            // fov.md §6a-§6b: meson goggles worn and a T-ray scanner carried, for the body whose sight this is.
            _aids.Update(_targetEntity, DetectionCenter);

            if (_mode != VisionMode.LineOfSight)
            {
                FillRooms();
                return;
            }

            // A frame that never rendered (minimised, no camera) leaves its cast for this one.
            CompleteCast();

            using (CastMarker.Auto())
                ScheduleCast();
        }

        private void HandleBeginContextRendering(ScriptableRenderContext context, System.Collections.Generic.List<Camera> cameras)
        {
            CompleteCast();
        }

        private void FillRooms()
        {
            Vector3 eye = DetectionCenter;
            TileCoord stands = TileMaps.TileUnder(Target.position);
            Matrix4x4 worldToTiles = TileMaps.FrameOf(stands.MapId).Matrix.inverse;
            Vector3 body = worldToTiles.MultiplyPoint3x4(Target.position);
            Vector2Int tile = stands.Grid;
            int half = (_tileSize - 1) / 2;
            Vector2Int tileOrigin = tile - new Vector2Int(half, half);

            if (stands.MapId != _sightMap)
            {
                _history.Forget();
                _rooms.Forget();
                _sightMap = stands.MapId;
            }

            // On a shuttle under way everything that isn't on it moves past.
            bool isMoved = !_hasCast || tileOrigin != _castTileOrigin || worldToTiles != _worldToTiles;
            _worldToTiles = worldToTiles;
            using (RoomsMarker.Auto())
            {
                _sightTiles.Fill(_tileKinds, _tileSize, new TileCoord(stands.MapId, tileOrigin));
                _rooms.Fill(_tileKinds, _seenTiles, _tileSize, new Vector2Int(half, half),
                    new Vector2(body.x - tile.x, body.z - tile.y), _mode == VisionMode.TileSight, SightSpread, DoorRange,
                    tileOrigin);

                // Most frames nothing moved a tile, and the texture still holds.
                if (!_fieldWritten || !_seenTiles.AsSpan().SequenceEqual(_fieldTiles))
                {
                    _seenTiles.CopyTo(_fieldTiles, 0);
                    VisionField.Write(_seenTiles, _tileSize, _field);
                    _fieldMap.SetPixelData(_field, 0);
                    _fieldMap.Apply(false);
                    _fieldWritten = true;
                    isMoved = true;
                }
            }

            Shader.SetGlobalTexture(FieldId, _fieldMap);
            Shader.SetGlobalFloat(RoundId, CornerRadius);
            Shader.SetGlobalMatrix(WorldToTilesId, worldToTiles);
            Shader.SetGlobalVector(VisionTileOriginId, new Vector4(tileOrigin.x, tileOrigin.y, _tileSize, 0f));
            Shader.SetGlobalVector(PlayerPosId, eye);
            Shader.SetGlobalFloat(ViewRangeId, ViewRange);
            Shader.SetGlobalFloat(WallMinYId, StationBounds.DeckHeight + WallMinHeight);
            Shader.SetGlobalFloat(RoomsId, 1f);
            Shader.SetGlobalFloat(ShadeId, OutOfSightBrightness);
            using (HistoryMarker.Auto())
                _history.Draw(_tileSize, tileOrigin, FadeSeconds, HideSeconds);

            _castCenter = eye;
            _castTileOrigin = tileOrigin;
            _hasCast = true;
            if (isMoved)
                SightChanges++;

            using (CullMarker.Auto())
                _culler.Cull(this, _targetEntity);
        }

        private void ScheduleCast()
        {
            int count = Mathf.Max(1, Mathf.CeilToInt(ViewConeWidth * RaysPerDegree));
            if (count != StepCount)
                EnsureBuffers(count);

            Vector3 center = DetectionCenter;
            float yaw = Target.eulerAngles.y;
            float stepAngle = ViewConeWidth / StepCount;
            int half = (_tileSize - 1) / 2;
            Vector2Int tileOrigin = new(Mathf.FloorToInt(center.x + 0.5f) - half, Mathf.FloorToInt(center.z + 0.5f) - half);

            VisionRayCommandsJob commands = new()
            {
                Center = center,
                FirstAngle = (yaw - (ViewConeWidth * 0.5f) + (stepAngle * 0.5f)) * Mathf.Deg2Rad,
                StepAngle = stepAngle * Mathf.Deg2Rad,
                Range = ViewRange,
                Query = new QueryParameters(VisionOccluder.Mask, false, QueryTriggerInteraction.Ignore, false),
                Commands = _rayCommands,
            };

            VisionHitsJob hits = new()
            {
                Center = center,
                Range = ViewRange,
                TileOrigin = tileOrigin,
                TileSize = _tileSize,
                Commands = _rayCommands,
                Hits = _rayHits,
                Depths = _jobDepths,
                DepthUpload = _jobDepthUpload,
                Points = _jobPoints,
                SeenTiles = _jobSeenTiles,
            };

            JobHandle filled = commands.Schedule(StepCount, 64);
            JobHandle cast = RaycastCommand.ScheduleBatch(_rayCommands, _rayHits, 32, 1, filled);
            _castHandle = hits.Schedule(cast);
            JobHandle.ScheduleBatchedJobs();

            _castPending = true;
            _pendingCenter = center;
            _pendingYaw = yaw;
            _pendingTileOrigin = tileOrigin;

            Shader.SetGlobalVector(PlayerPosId, center);
            Shader.SetGlobalFloat(PlayerAngleId, yaw * Mathf.Deg2Rad);
            Shader.SetGlobalFloat(ViewConeWidthId, ViewConeWidth * Mathf.Deg2Rad);
            Shader.SetGlobalFloat(ViewRangeId, ViewRange);
            Shader.SetGlobalFloat(DepthEpsilonId, DepthEpsilon);
            Shader.SetGlobalFloat(NearBubbleId, NearBubble);
            Shader.SetGlobalFloat(WallMinYId, StationBounds.DeckHeight + WallMinHeight);
            Shader.SetGlobalVector(VisionTileOriginId, new Vector4(tileOrigin.x, tileOrigin.y, _tileSize, 0f));
            Shader.SetGlobalFloat(RoomsId, 0f);
        }

        private void CompleteCast()
        {
            if (!_castPending)
                return;

            using (MapMarker.Auto())
            {
                _castHandle.Complete();
                _castPending = false;

                _jobDepths.CopyTo(_depths);
                _jobPoints.CopyTo(_viewPoints);
                _jobSeenTiles.CopyTo(_seenTiles);
                _visionMap.SetPixelData(_jobDepthUpload, 0);
                _visionMap.Apply(false);
                _tileMap.SetPixelData(_jobSeenTiles, 0);
                _tileMap.Apply(false);
                Shader.SetGlobalTexture(VisionMapId, _visionMap);
                Shader.SetGlobalVector(VisionMapTexelSizeId, new Vector4(1f / StepCount, 1f, StepCount, 1f));
                Shader.SetGlobalTexture(VisionTilesId, _tileMap);

                _castCenter = _pendingCenter;
                _castYaw = _pendingYaw;
                _castTileOrigin = _pendingTileOrigin;
                _hasCast = true;
                SightChanges++;
            }

            using (CullMarker.Auto())
                _culler.Cull(this, _targetEntity);
        }

        private void EnsureBuffers(int count)
        {
            _castHandle.Complete();
            _castPending = false;
            _hasCast = false;
            DisposeBuffers();

            StepCount = count;
            _viewPoints = new NativeArray<Vector3>(count, Allocator.Persistent);
            _rayCommands = new NativeArray<RaycastCommand>(count, Allocator.Persistent);
            _rayHits = new NativeArray<RaycastHit>(count, Allocator.Persistent);
            _jobDepths = new NativeArray<float>(count, Allocator.Persistent);
            _jobPoints = new NativeArray<Vector3>(count, Allocator.Persistent);
            _jobDepthUpload = new NativeArray<ushort>(count, Allocator.Persistent);
            _depths = new float[count];

            if (_visionMap != null)
                Destroy(_visionMap);

            _visionMap = new Texture2D(count, 1, TextureFormat.R16, false, true)
            {
                name = "VisionMap",
                wrapMode = TextureWrapMode.Repeat,
                // Point: the shader reads the bin a pixel's angle falls in, exactly as IsWithinDepths does.
                filterMode = FilterMode.Point,
            };

            // One texel per tile, covering every tile a ray can reach.
            _tileSize = (2 * (Mathf.CeilToInt(ViewRange) + 1)) + 1;
            _seenTiles = new byte[_tileSize * _tileSize];
            _tileKinds = new SightTileKind[_seenTiles.Length];
            _jobSeenTiles = new NativeArray<byte>(_seenTiles.Length, Allocator.Persistent);
            if (_tileMap == null || _tileMap.width != _tileSize)
            {
                if (_tileMap != null)
                    Destroy(_tileMap);

                _tileMap = new Texture2D(_tileSize, _tileSize, TextureFormat.R8, false, true)
                {
                    name = "VisionTiles",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Point,
                };
            }

            int width = _tileSize * VisionField.TexelsPerTile;
            _field = new byte[width * width * 2];
            _fieldTiles = new byte[_seenTiles.Length];
            _fieldWritten = false;
            if (_fieldMap == null || _fieldMap.width != width)
            {
                if (_fieldMap != null)
                    Destroy(_fieldMap);

                _fieldMap = new Texture2D(width, width, TextureFormat.RG16, false, true)
                {
                    name = "VisionField",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
            }
        }

        private void DisposeBuffers()
        {
            if (_viewPoints.IsCreated)
                _viewPoints.Dispose();
            if (_rayCommands.IsCreated)
                _rayCommands.Dispose();
            if (_rayHits.IsCreated)
                _rayHits.Dispose();
            if (_jobDepths.IsCreated)
                _jobDepths.Dispose();
            if (_jobPoints.IsCreated)
                _jobPoints.Dispose();
            if (_jobDepthUpload.IsCreated)
                _jobDepthUpload.Dispose();
            if (_jobSeenTiles.IsCreated)
                _jobSeenTiles.Dispose();
        }
    }
}
