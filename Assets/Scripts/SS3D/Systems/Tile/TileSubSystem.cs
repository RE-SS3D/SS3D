#pragma warning disable SS3D0016 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E-23)
#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using Coimbra;
using Cysharp.Threading.Tasks;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Application;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Management;
using SS3D.Data.Persistence;
using SS3D.Logging;
using SS3D.Systems.Area;
using SS3D.Systems.Persistence;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile.FloorVisuals;
using SS3D.Systems.Tile.SpawnPoints;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Tile
{
 
    /// <summary>
    /// Manages and keeps an inventory of all placed tiles. This is where all others scripts that use the tilemap should interact with.
    /// </summary>
    public partial class TileSubSystem : NetworkSubSystem
    {
	    public const string savePath = PersistencePaths.StationTemplates;

	    public const string legacySavePath = PersistencePaths.LegacyTilemaps;

	    public const string unnamedMapName = "UnnamedMap";

        private TileResourceLoader _loader;

        /// <summary>
        /// The asset catalog (loaded in its own Awake). Resolved on first use: FishNet 4 starts a pure client's tile
        /// objects before this subsystem's Start, and they look up their synced asset id here.
        /// </summary>
        public TileResourceLoader Loader
        {
            get => _loader != null ? _loader : _loader = GetComponent<TileResourceLoader>();
            private set => _loader = value;
        }
 
        private TileMap _currentMap;
        private TileQueryService _queryService;
        private ConstructionService _constructionService;
        private readonly SpawnPointRegistry _spawnPoints = new();
        public TileMap CurrentMap => _currentMap;
        public ITileQueryService QueryService => _queryService;
        public IConstructionService Construction => _constructionService;
        public SpawnPointRegistry SpawnPoints => _spawnPoints;

        public event Action OnMapCreated;

        /// <summary>
        /// On a remote client, as a tile object's spawn reaches it: at joining, or as its tile comes within the client's
        /// area of interest. It stands where it belongs and knows what it is by then.
        /// </summary>
        public event Action<PlacedTileObject> ClientPlacedObjectStarted;

        public string SavePath => savePath;

        // Placed objects spawned on a remote client before the client-local map was created.
        private readonly List<PlacedTileObject> _pendingClientPlaced = new();


        [ServerOrClient]
        protected override void OnStart()
        {
            base.OnStart();
            Setup();
        }

        // Integrity looks a blast or a hit queued this frame (IntegrityPresentationQueue), a few at a time.
        [ServerOrClient]
        private void LateUpdate() => StructuralDamage.IntegrityPresentationQueue.Drain();

        [ServerOrClient]
        private void Setup()
        {
            // Keep an empty map container for authoring and client AOI registration. A station is
            // restored only by Start Round (or an explicit Map Editor load), never by session boot.
            CreateMap(unnamedMapName);
            FlushPendingClientPlaced();
            if (IsServerInitialized && SubSystems.TryGet(out WorldReadiness.WorldReadinessSubSystem readiness))
                readiness.NotifyStationTemplateRestoreBeginning();
        }

        [ServerOrClient]
        private void CreateMap(string mapName)
        {
	        if (_currentMap != null)
	        {
                Log.Warning(this, $"A map is already loaded. {mapName}");
		        return;
	        }

			Log.Debug(this, $"Creating new tilemap {mapName}");

	        TileMap map = TileMap.Create(mapName);
	        map.transform.SetParent(transform);
	        _currentMap = map;
            WatchMapTags(map);
            map.RegisterMutationObserver(new WreckageMutationObserver(this));
            map.RegisterMutationObserver(new TileRemovalBroadcast(this));
            map.RegisterMutationObserver(new FloorPaintEraser(map, () => { if (IsServerInitialized) RequestFloorVisualsSync(); }));
	        _queryService = new TileQueryService(map);
	        _constructionService = new ConstructionService(map, _queryService);
            OnMapCreated?.Invoke();
        }

        public void RegisterTileMutationObserver(ITileMutationObserver observer)
        {
            _currentMap?.RegisterMutationObserver(observer);
        }

        public void UnregisterTileMutationObserver(ITileMutationObserver observer)
        {
            _currentMap?.UnregisterMutationObserver(observer);
        }

        /// <summary>
        /// Called by a placed tile object once its synced identity is applied on a remote client. Mirrors
        /// the object into the client-local map, queueing it if the map has not been created yet.
        /// </summary>
        public void NotifyClientPlacedObjectStarted(PlacedTileObject placed)
        {
            if (placed == null)
                return;

            if (_currentMap != null)
                _currentMap.AddClientPlacedObject(placed);
            else if (!_pendingClientPlaced.Contains(placed))
                _pendingClientPlaced.Add(placed);

            ClientPlacedObjectStarted?.Invoke(placed);
        }

        /// <summary>
        /// Called by a placed tile object despawning on a remote client.
        /// </summary>
        public void NotifyClientPlacedObjectStopped(PlacedTileObject placed)
        {
            if (placed == null)
                return;

            _pendingClientPlaced.Remove(placed);
            _currentMap?.RemoveClientPlacedObject(placed);
        }

        /// <summary>
        /// Notifies the tilemap that a tile cell's runtime state changed (e.g. door open/close).
        /// </summary>
        public void NotifyTileStateChanged(Vector3 worldPosition)
        {
            _currentMap?.NotifyTileStateChanged(worldPosition);
        }

        private void FlushPendingClientPlaced()
        {
            if (_currentMap == null || _pendingClientPlaced.Count == 0)
                return;

            foreach (PlacedTileObject placed in _pendingClientPlaced)
            {
                if (placed != null)
                    _currentMap.AddClientPlacedObject(placed);
            }

            _pendingClientPlaced.Clear();
        }

        [ServerOrClient]
        public GenericObjectSo GetAsset(string assetName) => Loader.GetAsset(assetName);

        [ServerOrClient]
        public GenericObjectSo GetAsset(ushort assetId) => Loader?.GetAsset(assetId);

        /// <summary>
        /// Resolves a saved tile object or item by prefab id, then by name (see <see cref="SavedAssetLookup"/>).
        /// </summary>
        [ServerOrClient]
        public GenericObjectSo GetSavedAsset(string id, string savedName) => Loader?.GetSavedAsset(id, savedName);

        [ServerOrClient]
        public ushort TryGetAssetId(GenericObjectSo asset) => Loader?.Catalog.TryGetAssetId(asset) ?? TileAssetCatalog.InvalidAssetId;

        [ServerOrClient]
        public GenericObjectSo GetAsset(ObjectAssetReference asset) => Loader.GetAsset(asset);

        /// <summary>The asset whose prefab has this id, or null without a warning: for what may well have none (a severed limb).</summary>
        [ServerOrClient]
        public GenericObjectSo GetAssetById(string id) => Loader?.GetAssetById(id);

        [Server]
        private bool PlaceObject(GenericObjectSo genericObjectSo, Vector3 placePosition, Direction dir, bool replaceExisting,
            bool skipBuildCheck = false)
        {
	        switch (genericObjectSo)
	        {
		        case TileObjectSo so:
			        return _constructionService.TryPlaceTile(so, placePosition, dir, replaceExisting, skipBuildCheck).Success;
		        case ItemObjectSo so:
			        return _constructionService.TryPlaceItem(so, placePosition,
                        SS3D.Systems.Inventory.Items.ItemPlacement.WorldRotation(so, TileHelper.GetRotationAngle(dir))).Success;
	        }

	        return false;
        }

        [Server]
        public void SyncFloorDecalsToClients()
        {
            if (_currentMap == null)
                return;

            var chunks = new List<SyncedFloorDecalChunk>();
            foreach (TileChunk chunk in _currentMap.GetAllChunks())
            {
                ushort[] ids = chunk.CopyFloorDecalIds();
                if (ids == null)
                    continue;

                Vector2Int key = _currentMap.GetKey(chunk.GetWorldPosition(0, 0));
                chunks.Add(new SyncedFloorDecalChunk
                {
                    chunkKeyX = key.x,
                    chunkKeyY = key.y,
                    floorDecalIds = ids,
                });
            }

            RpcSyncFloorDecals(chunks.ToArray());
            SyncFloorPaintToClients();
        }

        private bool _floorVisualsSyncQueued;

        /// <summary>
        /// Sends floor decals and paint once, at the end of this frame: a map editor stroke changes many tiles in one
        /// gesture, and each change asks for a sync.
        /// </summary>
        [Server]
        public void RequestFloorVisualsSync()
        {
            if (_floorVisualsSyncQueued)
                return;

            _floorVisualsSyncQueued = true;
            FlushFloorVisualsSync().Forget();
        }

        private async UniTaskVoid FlushFloorVisualsSync()
        {
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            _floorVisualsSyncQueued = false;
            if (IsServerInitialized)
                SyncFloorDecalsToClients();
        }

        [Server]
        private void SyncFloorPaintToClients()
        {
            var chunks = new List<SyncedFloorPaintChunk>();
            foreach (TileChunk chunk in _currentMap.GetAllChunks())
            {
                ushort[] paint = chunk.CopyFloorPaint();
                if (paint != null)
                    chunks.Add(new SyncedFloorPaintChunk { chunkKey = _currentMap.GetKey(chunk.GetWorldPosition(0, 0)), floorPaint = paint });
            }

            RpcSyncFloorPaint(chunks.ToArray());
        }

        [ObserversRpc(BufferLast = true)]
        private void RpcSyncFloorPaint(SyncedFloorPaintChunk[] chunks)
        {
            var list = new List<(Vector2Int chunkKey, ushort[] floorPaint)>(chunks?.Length ?? 0);
            if (chunks != null)
            {
                foreach (SyncedFloorPaintChunk chunk in chunks)
                    list.Add((chunk.chunkKey, chunk.floorPaint));
            }

            FloorPaintView.ReplaceChunks(list);
        }

        [Serializable]
        private struct SyncedFloorPaintChunk
        {
            public Vector2Int chunkKey;
            public ushort[] floorPaint;
        }


        [ObserversRpc(BufferLast = true)]
        private void RpcSyncFloorDecals(SyncedFloorDecalChunk[] chunks)
        {
            FloorDecalView view = FloorDecalView.Instance;
            if (view == null)
                return;

            var list = new List<(Vector2Int chunkKey, ushort[] decalIds)>();
            if (chunks != null)
            {
                foreach (SyncedFloorDecalChunk chunk in chunks)
                {
                    list.Add((
                        new Vector2Int(chunk.chunkKeyX, chunk.chunkKeyY),
                        chunk.floorDecalIds));
                }
            }

            view.ReplaceClientChunks(list);
        }

        /// <summary>
        /// Server notice sent before a blast resolves, so the breaks that follow know where it came from and throw their
        /// debris outward (<see cref="BlastDebrisPush"/>). One-shot — do not BufferLast.
        /// </summary>
        [Server]
        public void ServerNotifyBlastStarted(Vector3 worldPosition, float reach)
        {
            RpcBlastStarted(worldPosition, reach);
        }

        [ObserversRpc(RunLocally = true)]
        private void RpcBlastStarted(Vector3 worldPosition, float reach)
        {
            if (IsClientInitialized)
                BlastDebrisPush.Begin(worldPosition, reach);
        }

        /// <summary>
        /// Server entry for blast detonation VFX, after the blast resolved. <paramref name="flameTiles"/> are the tiles
        /// it reached (<see cref="BlastFlameTiles.Pack"/>); <paramref name="reach"/> how many tiles it reaches, which sets
        /// how far away it is felt. One-shot — do not BufferLast.
        /// </summary>
        [Server]
        public void ServerNotifyBlastDetonated(Vector3 worldPosition, float yield, float reach, bool smallSound = false,
            byte[] flameTiles = null)
        {
            RpcBlastDetonated(worldPosition, yield, reach, smallSound, flameTiles ?? Array.Empty<byte>());
        }

        [ObserversRpc(RunLocally = true)]
        private void RpcBlastDetonated(Vector3 worldPosition, float yield, float reach, bool smallSound, byte[] flameTiles)
        {
            // Client presentation only. RunLocally ran it on a dedicated server too, which built bursts, flame fronts
            // and scorch decals for nobody; the decals outlived the round reset (2026-12-10 playtest).
            if (!IsClientInitialized)
                return;

            BlastVfxPresenter.Play(worldPosition, yield, reach, flameTiles);
            if (_structuralAudio != null)
                _structuralAudio.OnBlast(worldPosition, yield, reach, smallSound);
        }

        [Server]
        public void ServerNotifyStructuralImpact(Vector3 point, Vector3 normal, StructuralMaterial material,
            StructuralImpactCue cue, bool mechanism = false)
        {
            RpcStructuralImpact(point, normal, material, cue, mechanism);
        }

        [ObserversRpc(RunLocally = true)]
        private void RpcStructuralImpact(Vector3 point, Vector3 normal, StructuralMaterial material,
            StructuralImpactCue cue, bool mechanism)
        {
            if (!IsClientInitialized)
                return;

            // A zero normal means no measured surface: no contact particles. A break without a surface is a
            // window, table or door that just came apart, so it bursts into fragments on every side.
            if (normal.sqrMagnitude > 0.0001f)
                SteelWallDamageVfx.PlayImpact(point, normal, (byte)material, mechanism: mechanism);
            else if (cue is StructuralImpactCue.Break or StructuralImpactCue.BlastBreak)
                DebrisSpriteVfx.PlayBreak(point, material, mechanism);

            if (_structuralAudio != null)
                _structuralAudio.OnImpact(point, material, cue);
        }

        [Serializable]
        private struct SyncedFloorDecalChunk
        {
            public int chunkKeyX;
            public int chunkKeyY;
            public ushort[] floorDecalIds;
        }

        [Server]
        public bool CanBuild(TileObjectSo tileObjectSo, Vector3 placePosition, Direction dir, bool replaceExisting)
        {
            return _constructionService.TryPreviewTile(tileObjectSo, placePosition, dir, replaceExisting).CanBuild;
        }

        [Server]
        public void Save(string mapName, bool overwrite)
        {
			Log.Debug(this, $"Saving station template {mapName}");

            if (SubSystems.TryGet(out PersistenceSubSystem persistenceSubSystem))
            {
                persistenceSubSystem.SaveStationTemplate(mapName, overwrite);
                return;
            }

            SavedTileMap mapSave = _currentMap.Save();
            LocalStorage.SaveObject(legacySavePath + "/" + mapName, mapSave, overwrite);
        }

        [Server]
        public void Load()
        {
            LoadAsync().Forget();
        }

        [Server]
        public async UniTask LoadAsync()
        {
            string editorTemplate = UnityEngine.Application.isEditor
                ? ScriptableSettings.GetOrFind<ApplicationSettings>().EditorStationTemplate?.Trim()
                : null;

            if (SubSystems.TryGet(out PersistenceSubSystem persistenceSubSystem))
            {
                // Editor playtests can pin a small template; a missing one falls back to most recent.
                if (!string.IsNullOrEmpty(editorTemplate))
                {
                    Log.Debug(this, $"Loading editor station template {editorTemplate}");
                    if (await persistenceSubSystem.LoadStationTemplateAsync(editorTemplate))
                    {
                        SyncFloorDecalsToClients();
                        return;
                    }

                    Log.Warning(this, $"Editor station template '{editorTemplate}' not found; loading most recent");
                }

                Log.Debug(this, "Loading most recent station template");
                if (!await persistenceSubSystem.LoadMostRecentStationTemplateAsync())
                {
                    NotifyEmptyMapReady();
                }

                SyncFloorDecalsToClients();
                return;
            }

	        SavedTileMap mapSave = LocalStorage.LoadMostRecentObject<SavedTileMap>(legacySavePath);
            await LoadLegacyMapAsync(mapSave);
            SyncFloorDecalsToClients();
        }

        [Server]
        public void Load(string mapName)
        {
            LoadAsync(mapName).Forget();
        }

        [Server]
        public async UniTask LoadAsync(string mapName)
        {
            Log.Debug(this, $"Loading station template {mapName}");

            if (SubSystems.TryGet(out PersistenceSubSystem persistenceSubSystem))
            {
                if (!await persistenceSubSystem.LoadStationTemplateAsync(mapName))
                {
                    NotifyEmptyMapReady();
                }

                SyncFloorDecalsToClients();
                return;
            }

            SavedTileMap mapSave = LocalStorage.LoadObject<SavedTileMap>(legacySavePath + "/" + mapName);
            await LoadLegacyMapAsync(mapSave);
            SyncFloorDecalsToClients();
        }

        /// <summary>
        /// Legacy flat-JSON load path (no PersistenceSubSystem). Still must defer area flood
        /// until every tile object has been placed.
        /// </summary>
        private void LoadLegacyMap(SavedTileMap mapSave)
        {
            IEnumerator routine = LoadLegacyMapRoutine(mapSave, timeSlice: false);
            while (routine.MoveNext())
            {
            }
        }

        private async UniTask LoadLegacyMapAsync(SavedTileMap mapSave)
        {
            IEnumerator routine = LoadLegacyMapRoutine(mapSave, timeSlice: true);
            while (routine.MoveNext())
                await UniTask.Yield();
        }

        private IEnumerator LoadLegacyMapRoutine(SavedTileMap mapSave, bool timeSlice)
        {

            if (SubSystems.TryGet(out AreaSubSystem areaSubSystem))
            {
                areaSubSystem.BeginDeferredAreaFlood();
            }

            WorldSimSuspension.Scope simsPaused = WorldSimSuspension.Begin("map load");

            _currentMap?.BeginBulkMutation();

            try
            {
                IEnumerator load = _currentMap.LoadRoutine(mapSave, invokeMapLoadedEvent: true, yieldFrames: timeSlice);
                while (load.MoveNext())
                    yield return load.Current;
                if ((mapSave.hasAuthoredAreas || mapSave.savedAreas is { Length: > 0 }) &&
                    SubSystems.TryGet(out AreaSubSystem restoredAreas))
                {
                    restoredAreas.BeginTemplateRestore(mapSave.savedAreas);
                    restoredAreas.RestoreFromSave(mapSave.savedAreas, mapSave.hasAuthoredAreas);
                }
            }
            finally
            {
                _currentMap?.EndBulkMutation();

                simsPaused.Dispose();

                if (SubSystems.TryGet(out AreaSubSystem areaAfterLoad))
                {
                    areaAfterLoad.EndDeferredAreaFlood();
                }

                if (SubSystems.TryGet(out WorldReadiness.WorldReadinessSubSystem readiness))
                {
                    readiness.NotifyLegacyMapLoadComplete();
                }
            }
        }

        private static void NotifyEmptyMapReady()
        {
            if (SubSystems.TryGet(out AreaSubSystem areaSubSystem))
            {
                // No BeginDeferred was paired; still signal flood-complete / empty ready.
                areaSubSystem.EndDeferredAreaFlood();
            }

            if (SubSystems.TryGet(out WorldReadiness.WorldReadinessSubSystem readiness))
            {
                readiness.NotifyLegacyMapLoadComplete();
            }
        }

        [Server]
        public void ResetSave()
        {
            _currentMap.Clear();
            _spawnPoints.Clear();
            Save("UnnamedMap", true);
            Log.Warning(this, "Tilemap resetted. Existing savefile has been wiped");
        }

        /// <summary>
        /// Clears authored spawn and gas markers. Called from <see cref="TileMap.Clear"/> so map wipe /
        /// template restore cannot leave stale markers when a template lacks their chunk.
        /// </summary>
        public void ClearMarkers()
        {
            _spawnPoints.Clear();
            _gasMarkers.Clear();
            if (IsServerInitialized)
            {
                _steelWreckage.Clear();
                if (SubSystems.TryGet(out SS3D.Systems.Combat.NapalmSubSystem napalm)) napalm.ClearFuel();
                MapEditor.Liquids.MapEditorLiquids.Current?.ServerMapCleared();
                MapEditor.Gases.MapEditorGases.Current?.ServerMapCleared();
            }
        }

        public bool MapNameAlreadyExist(string name)
        {
            if (SubSystems.TryGet(out PersistenceSubSystem persistenceSubSystem))
            {
                return persistenceSubSystem.StationTemplateExists(name);
            }

            return LocalStorage.FolderAlreadyContainsName(savePath, name)
                || LocalStorage.FolderAlreadyContainsName(legacySavePath, name);
        }
    }
}