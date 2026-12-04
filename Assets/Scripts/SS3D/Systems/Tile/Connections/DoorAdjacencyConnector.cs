using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.Persistence;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections.AdjacencyTypes;
using UnityEngine;

namespace SS3D.Systems.Tile.Connections
{
    /// <summary>
    /// Connector for doors, handling adding wall caps and the floor visual under the door.
    /// The floor is two half tiles (<see cref="AirlockFloorVisual"/>), each copying the floor on its
    /// side of the door. The server finds those floors and syncs their tile asset ids. A side with no
    /// floor to copy leaves its half open, and the door then stops covering the plenum
    /// (<see cref="CoversPlenum"/>, read by <see cref="TileUnderfloorVisibility"/>) so it shows through.
    /// A door set over a floor keeps that floor instead (<see cref="KeepFloor"/>): it is saved with the door.
    /// </summary>
    public class DoorAdjacencyConnector : EngineDrivenHorizontalConnector, IPersistentSetup
    {
        private enum DoorType
        {
            Single,
            Double
        };

        private static readonly DoorConnectionRule DoorRule = new();

        public Direction DoorDirection => ResolveDoorDirection();

        protected override IMeshAndDirectionResolver AdjacencyResolver => null;

        protected override IMeshAndDirectionResolver EngineMeshResolver => null;

        private const float WallCapDistanceFromCentre = 0f;

        [SerializeField]
        private GameObject wallCapPrefab = null;

        [SerializeField]
        private DoorType doorType;

        [SerializeField]
        [Tooltip("Visual-only floor instantiated under the door. Network, collider and interaction components are stripped.")]
        private GameObject floorPrefab = null;

        private GameObject[] _wallCaps = new GameObject[4];

        /// <summary>One floor per tile the door covers: a wide door has one under each half of its opening.</summary>
        private readonly System.Collections.Generic.List<GameObject> _floors = new();

        private readonly System.Collections.Generic.List<AirlockFloorVisual> _floorVisuals = new();

        /// <summary>Tiles along the door's run: 2 for a wide door, which extends toward its local -X from the anchor.</summary>
        private int Width => _placedObject != null && _placedObject.tileObjectSO != null
            ? Mathf.Max(1, _placedObject.tileObjectSO.width)
            : TryGetComponent(out PlacedTileObject placed) && placed.tileObjectSO != null ? Mathf.Max(1, placed.tileObjectSO.width) : 1;

        /// <summary>Tile asset id of the floor in front of the door (its facing side); invalid when there is none to copy.</summary>
        private readonly SyncVar<ushort> _frontFloorId = new(TileAssetCatalog.InvalidAssetId);

        /// <summary>Tile asset id of the floor behind the door; invalid when there is none to copy.</summary>
        private readonly SyncVar<ushort> _backFloorId = new(TileAssetCatalog.InvalidAssetId);

        /// <summary>
        /// A bit per direction where a dual-grid wall stands beside the door: that wall draws its own end there, so the
        /// door adds no wall cap (owner, 2026-12-02: the cap belongs to the wall, not the airlock).
        /// </summary>
        private readonly SyncVar<byte> _selfCappedSides = new();

        private byte _pendingSelfCappedSides;
        private bool _hasPendingSelfCappedSides;

        /// <summary>
        /// The floor that stood in the door's cell when it was set there (server only), which both halves wear: an airlock
        /// placed on a wood tile stays wood, whatever lies beside it. A door set into a wall replaced no floor, so it
        /// copies the floors on its two sides.
        /// </summary>
        private TileObjectSo _keptFloor;

        private ushort _pendingFrontFloorId = TileAssetCatalog.InvalidAssetId;
        private ushort _pendingBackFloorId = TileAssetCatalog.InvalidAssetId;
        private bool _hasPendingSideFloors;

        protected override void OnAwake()
        {
            base.OnAwake();
            _frontFloorId.OnChange += SyncSideFloor;
            _backFloorId.OnChange += SyncSideFloor;
            _selfCappedSides.OnChange += SyncSelfCappedSides;
        }

        public override IConnectionRule ConnectionRule => DoorRule;

        /// <summary>
        /// Both halves wear a floor, so the door hides the plenum and what runs under it. False while
        /// either half is open; doors without a floor visual always cover.
        /// </summary>
        public bool CoversPlenum => floorPrefab == null
            || (FrontFloorId != TileAssetCatalog.InvalidAssetId && BackFloorId != TileAssetCatalog.InvalidAssetId);

        // Unspawned on the server, the latest values wait in the pending fields until OnStartServer.
        private ushort FrontFloorId => _hasPendingSideFloors ? _pendingFrontFloorId : _frontFloorId.Value;

        private ushort BackFloorId => _hasPendingSideFloors ? _pendingBackFloorId : _backFloorId.Value;

        public override void OnStartServer()
        {
            base.OnStartServer();

            if (_hasPendingSideFloors)
                PublishSideFloors(_pendingFrontFloorId, _pendingBackFloorId);

            if (_hasPendingSelfCappedSides)
                PublishSelfCappedSides(_pendingSelfCappedSides);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();

            if (!IsServerInitialized)
                ApplySideFloors();
        }

        public override void SetAdjacencyConnections(byte horizontalConnections)
        {
            TileMap map = SubSystems.GetOrNull<TileSubSystem>()?.CurrentMap;

            // Before the caps are applied; published after, as the side floors are.
            _pendingSelfCappedSides = SelfCappedSidesAround(map);
            _hasPendingSelfCappedSides = true;
            base.SetAdjacencyConnections(horizontalConnections);

            if (NetworkObject != null && NetworkObject.IsSpawned && IsServerInitialized)
                PublishSelfCappedSides(_pendingSelfCappedSides);

            if (map != null)
                RefreshSideFloors(map);
        }

        /// <summary>
        /// Server: re-read the floors in front of and behind the door, sync them, and refresh what the
        /// door covers when that changed. <see cref="TileMap"/> calls this when a turf beside a door
        /// is placed or cleared; the adjacency engine calls it when the door itself is placed.
        /// </summary>
        public void RefreshSideFloors(TileMap map)
        {
            if (floorPrefab == null || map == null)
                return;

            Setup();
            Direction front = DoorDirection;
            ushort keptId = _keptFloor != null
                ? SubSystems.GetOrNull<TileSubSystem>()?.TryGetAssetId(_keptFloor) ?? TileAssetCatalog.InvalidAssetId
                : TileAssetCatalog.InvalidAssetId;
            ushort frontId = keptId != TileAssetCatalog.InvalidAssetId ? keptId : FindCopyableFloorId(map, front);
            ushort backId = keptId != TileAssetCatalog.InvalidAssetId ? keptId : FindCopyableFloorId(map, TileHelper.GetOpposite(front));
            if (frontId == FrontFloorId && backId == BackFloorId)
                return;

            _pendingFrontFloorId = frontId;
            _pendingBackFloorId = backId;
            _hasPendingSideFloors = true;

            // NetworkObject first — IsServer NREs when _networkObjectCache is null (EditMode).
            bool spawnedServer = NetworkObject != null && NetworkObject.IsSpawned && IsServerInitialized;
            if (spawnedServer || !UnityEngine.Application.isPlaying)
                PublishSideFloors(frontId, backId);

            ApplySideFloors();
            RefreshUnderfloor(map);
        }

        /// <summary>
        /// Server: the floor this door replaced when it was set over it. Both halves wear it from now on, wherever the
        /// neighbouring floors are. A floor a half tile can't copy (carpet, palette floors) is ignored, and the door
        /// copies its sides as before.
        /// </summary>
        public void KeepFloor(TileObjectSo floor)
        {
            _keptFloor = floor != null && ResolveHalfMaterial(floor) != null ? floor : null;
            RefreshSideFloors(SubSystems.GetOrNull<TileSubSystem>()?.CurrentMap);
        }

        public string SetupKey => "airlockFloor";

        public string CaptureSetup() => _keptFloor == null ? null : JsonUtility.ToJson(new FloorSetup { floor = _keptFloor.NameString });

        public void RestoreSetup(string json)
        {
            _keptFloor = null;
            if (!string.IsNullOrEmpty(json))
            {
                FloorSetup setup = new();
                JsonUtility.FromJsonOverwrite(json, setup);
                _keptFloor = SubSystems.GetOrNull<TileSubSystem>()?.GetAsset(setup.floor) as TileObjectSo;
            }

            RefreshSideFloors(SubSystems.GetOrNull<TileSubSystem>()?.CurrentMap);
        }

        [System.Serializable]
        private sealed class FloorSetup
        {
            public string floor;
        }

        /// <summary>Every tile the door covers shows or hides what runs under it.</summary>
        private void RefreshUnderfloor(TileMap map)
        {
            for (int i = 0; i < Width; i++)
                TileUnderfloorVisibility.RefreshUnderfloorAt(map, transform.TransformPoint(new Vector3(-i, 0f, 0f)));
        }

        /// <summary>
        /// Rebuilds wall caps after replicated tile identity is available on the client.
        /// </summary>
        public void RefreshWallCapsFromSyncedAdjacencies()
        {
            Setup();
            ApplyEngineConnections(SyncedEngineConnections);
        }

        protected override void ApplyEngineConnections(byte horizontalConnections)
        {
            Setup();
            if (_adjacencyMap == null)
                return;

            _adjacencyMap.DeserializeFromByte(horizontalConnections);
            EnsureFloor();
            ApplySideFloors();
            UpdateWallCaps();
        }

        private ushort FindCopyableFloorId(TileMap map, Direction side)
        {
            if (!TileHelper.IsCardinalDirection(side))
                return TileAssetCatalog.InvalidAssetId;

            var offset = TileHelper.ToCardinalVector(side);
            Vector3 cell = transform.position + new Vector3(offset.Item1, 0f, offset.Item2);
            if (!map.TryGetTileLocation(TileLayer.Turf, cell, out ITileLocation location)
                || !location.TryGetPlacedObject(out PlacedTileObject turf)
                || turf == null
                || turf.tileObjectSO == null
                || turf.GenericType != TileObjectGenericType.Floor)
                return TileAssetCatalog.InvalidAssetId;

            if (ResolveHalfMaterial(turf.tileObjectSO) == null)
                return TileAssetCatalog.InvalidAssetId;

            return SubSystems.GetOrNull<TileSubSystem>()?.TryGetAssetId(turf.tileObjectSO) ?? TileAssetCatalog.InvalidAssetId;
        }

        private Material ResolveSyncedHalfMaterial(ushort assetId)
        {
            if (assetId == TileAssetCatalog.InvalidAssetId)
                return null;

            return SubSystems.GetOrNull<TileSubSystem>()?.GetAsset(assetId) is TileObjectSo floor
                ? ResolveHalfMaterial(floor)
                : null;
        }

        private Material ResolveHalfMaterial(TileObjectSo floor)
        {
            if (floor.PrefabAsset == null || !floorPrefab.TryGetComponent(out AirlockFloorVisual visualConfig))
                return null;

            GameObject prefab = Assets.Get<GameObject>(floor.PrefabAsset);
            return AirlockFloorSides.GetHalfMaterial(prefab, visualConfig.AtlasMaterials);
        }

        private void PublishSideFloors(ushort frontId, ushort backId)
        {
            _frontFloorId.Value = frontId;
            _backFloorId.Value = backId;
            _hasPendingSideFloors = false;
        }

        private void SyncSideFloor(ushort _, ushort __, bool asServer)
        {
            if (asServer)
                return;

            ApplySideFloors();
            TileMap map = SubSystems.GetOrNull<TileSubSystem>()?.CurrentMap;
            if (map != null)
                RefreshUnderfloor(map);
        }

        private void ApplySideFloors()
        {
            if (_floorVisuals.Count == 0)
                return;

            Direction front = DoorDirection;
            Material frontMaterial = ResolveSyncedHalfMaterial(FrontFloorId);
            Material backMaterial = ResolveSyncedHalfMaterial(BackFloorId);
            bool frontIsSubmesh0 = AirlockFloorSides.SubmeshToward(front) == 0;

            // A wide door's tiles all copy the floors in front of and behind its anchor tile.
            foreach (AirlockFloorVisual floorVisual in _floorVisuals)
            {
                if (floorVisual == null)
                    continue;

                floorVisual.Apply(
                    AirlockFloorSides.UsesNorthSouthMesh(front),
                    frontIsSubmesh0 ? frontMaterial : backMaterial,
                    frontIsSubmesh0 ? backMaterial : frontMaterial);
            }

            RefreshHostRenderers();
        }

        private void EnsureFloor()
        {
            if (floorPrefab == null)
                return;

            // The width can arrive after the first call (a client learns the tile asset from a SyncVar).
            for (int i = _floors.Count; i < Width; i++)
                _floors.Add(CreateFloor(i));

            RefreshHostRenderers();
        }

        private GameObject CreateFloor(int tile)
        {
            GameObject floor = Instantiate(floorPrefab, transform);
            floor.name = tile == 0 ? "DoorFloor" : $"DoorFloor{tile}";
            floor.transform.localPosition = new Vector3(-tile, 0f, 0f);
            floor.transform.rotation = Quaternion.identity;

            // Visual only: the plenum below already supports and collides; the door owns interaction.
            // Destroy dependents first: SimpleExaminable [RequireComponent]s Selectable, and Unity refuses
            // to remove a component another one still requires. Reverse order removes later-added first.
            MonoBehaviour[] behaviours = floor.GetComponentsInChildren<MonoBehaviour>(true);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = behaviours.Length - 1; i >= 0; i--)
                {
                    MonoBehaviour behaviour = behaviours[i];
                    if (behaviour == null || behaviour is FishNet.Object.NetworkObject or AirlockFloorVisual)
                        continue;

                    if (pass == 0 && behaviour is SS3D.Systems.Selection.Selectable)
                        continue;

                    Object.DestroyImmediate(behaviour);
                }
            }

            foreach (Collider floorCollider in floor.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(floorCollider);

            if (floor.TryGetComponent(out FishNet.Object.NetworkObject networkObject))
                Object.DestroyImmediate(networkObject);

#if UNITY_SERVER
            ServerVisualsUtility.DisableRenderingComponents(floor);
#endif

            _floorVisuals.Add(floor.GetComponent<AirlockFloorVisual>());
            return floor;
        }

        private void RefreshHostRenderers()
        {
            // Children are Instantiated after FishNet may have cached renderers; refresh host AOI visibility
            // so newly added MeshRenderers hide with the parent door when out of observers.
            if (TryGetComponent(out PlacedTileObject placed))
                placed.RefreshHostVisibility();
            else if (TryGetComponent(out FishNet.Object.NetworkObject nob) && nob.IsSpawned)
                nob.UpdateRenderers(false);
        }

        private void CreateWallCaps(bool isPresent, Direction direction)
        {
            int capIndex = GetWallCapIndex(direction);
            if (isPresent && _wallCaps[capIndex] == null)
            {
                _wallCaps[capIndex] = CreateWallCap(direction);
                _wallCaps[capIndex].name = $"WallCap{capIndex}";
            }
            else if (!isPresent && _wallCaps[capIndex] != null)
            {
                Object.DestroyImmediate(_wallCaps[capIndex]);
                _wallCaps[capIndex] = null;
            }
        }

        private void UpdateWallCaps()
        {
            if (wallCapPrefab == null || _adjacencyMap == null)
                return;

            Direction outFacing = TileHelper.GetNextCardinalDir(DoorDirection);
            Direction inFacing = TileHelper.GetOpposite(outFacing);
            CreateWallCaps(_adjacencyMap.HasConnection(outFacing) && !IsSelfCapped(outFacing), outFacing);
            CreateWallCaps(_adjacencyMap.HasConnection(inFacing) && !IsSelfCapped(inFacing), inFacing);
        }

        private bool IsSelfCapped(Direction side)
        {
            byte sides = _hasPendingSelfCappedSides ? _pendingSelfCappedSides : _selfCappedSides.Value;
            return (sides & (1 << (int)side)) != 0;
        }

        /// <summary>Server: the sides where a dual-grid wall stands beside any of the door's cells.</summary>
        private byte SelfCappedSidesAround(TileMap map)
        {
            Setup();
            if (map == null || _placedObject == null)
                return 0;

            List<Vector2Int> cells = TileFootprint.WorldCells(_placedObject);
            byte sides = 0;
            for (Direction side = Direction.North; side <= Direction.NorthWest; side += 2)
            {
                System.Tuple<int, int> step = TileHelper.ToCardinalVector(side);
                foreach (Vector2Int cell in cells)
                {
                    Vector2Int beside = cell + new Vector2Int(step.Item1, step.Item2);
                    if (cells.Contains(beside)
                        || !map.TryGetTileLocation(_placedObject.Layer, new Vector3(beside.x, 0f, beside.y), out ITileLocation location)
                        || !location.TryGetPlacedObject(out PlacedTileObject neighbour)
                        || neighbour == null
                        || !neighbour.TryGetComponent(out DualGrid.DualGridWallConnector _))
                    {
                        continue;
                    }

                    sides |= (byte)(1 << (int)side);
                    break;
                }
            }

            return sides;
        }

        private void PublishSelfCappedSides(byte sides)
        {
            _selfCappedSides.Value = sides;
            _hasPendingSelfCappedSides = false;
        }

        private void SyncSelfCappedSides(byte _, byte __, bool asServer)
        {
            if (!asServer)
                RefreshWallCapsFromSyncedAdjacencies();
        }

        private GameObject CreateWallCap(Direction direction)
        {
            GameObject wallCap = Instantiate(wallCapPrefab, transform);

            if (wallCap.TryGetComponent(out FishNet.Object.NetworkObject networkObject))
                Object.DestroyImmediate(networkObject);

#if UNITY_SERVER
            ServerVisualsUtility.DisableRenderingComponents(wallCap);
#endif

            Direction cardinalDirectionInput = TileHelper.GetRelativeDirection(direction, DoorDirection);
            var cardinal = TileHelper.ToCardinalVector(cardinalDirectionInput);
            float rotation = TileHelper.AngleBetween(direction, DoorDirection);

            wallCap.transform.localRotation = Quaternion.Euler(0, rotation, 0);
            wallCap.transform.localPosition = new Vector3(cardinal.Item1 * WallCapDistanceFromCentre, 0, cardinal.Item2 * WallCapDistanceFromCentre);

            // The left end of a wide door is its far tile, (Width - 1) tiles along local -X.
            if (direction == TileHelper.GetOpposite(TileHelper.GetNextCardinalDir(DoorDirection)))
                wallCap.transform.localPosition += new Vector3(1 - Width, 0f, 0f);

            RefreshHostRenderers();

            return wallCap;
        }

        private Direction ResolveDoorDirection()
        {
            if (_placedObject != null)
                return _placedObject.Direction;

            int directionIndex = Mathf.RoundToInt(transform.eulerAngles.y / 45f) % 8;
            if (directionIndex < 0)
                directionIndex += 8;

            return (Direction)directionIndex;
        }

        private int GetWallCapIndex(Direction dir)
        {
            return (int)dir / 2;
        }
    }
}
