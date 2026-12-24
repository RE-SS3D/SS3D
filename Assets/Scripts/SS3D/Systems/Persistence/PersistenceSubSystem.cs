using Coimbra.Services.Events;
using Cysharp.Threading.Tasks;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Persistence;
using SS3D.Data.Management;
using SS3D.Logging;
using SS3D.Permissions;
using SS3D.Permissions.Events;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Electricity;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.GasMarkers;
using SS3D.Systems.Tile.SpawnPoints;
using FishNet;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Persistence
{
    /// <summary>
    /// Server-only orchestrator for layered contributor-based persistence.
    /// </summary>
    public sealed class PersistenceSubSystem : SubSystem
    {
        private readonly IPersistenceStore _store = new EnvelopePersistenceStore();
        private readonly List<IPersistenceContributor> _contributors = new();

        /// <summary>Map files' lineage and hashes, read once until a file changes (picker labels, a load's lineage).</summary>
        private readonly MapFileCache _mapFiles = new();
        private bool _serverMetaLoaded;

        // Chunks the last loaded file held that no contributor here reads (metadata a newer build added, such as a
        // map's lineage). They are written back on save, so an older build doesn't strip them.
        private readonly Dictionary<PersistenceLayer, List<PersistenceChunk>> _carriedChunks = new();

        // What the loaded station was based on: stamped from the official file's bytes when an official map loads, read
        // from the file's lineage chunk when a user map loads. Written into user maps only.
        private MapLineage _lineage;

        // Only successful operations establish an editor save point / template identity.
        public bool IsRestoringStationTemplate { get; private set; }
        private bool _incompleteStationRestore;
        public event Action<string> StationTemplateSaved;
        public event Action<string> StationTemplateLoaded;

        /// <summary>
        /// The schema version of the last station template loaded; above
        /// <see cref="PersistenceEnvelope.CurrentSchemaVersion"/> when a newer build saved it.
        /// </summary>
        public int LastLoadedSchemaVersion { get; private set; }

        /// <summary>The last loaded template came from a newer build, so some of its settings may be missing.</summary>
        public bool LastLoadWasNewerVersion => PersistenceEnvelope.IsNewerThanThisBuild(LastLoadedSchemaVersion);

        public event Action<PersistenceLayer> OnBeforeRestore;

        public event Action<PersistenceLayer> OnAfterRestore;

        public event Action<PersistenceLayer> OnBeforeCapture;

        protected override void OnAwake()
        {
            base.OnAwake();
            // Contributors must exist before LoadServerMeta. Hub NetworkBehaviour.OnStartServer
            // can run after Awakes but before Unity Start — keep registration here, not in OnStart.
            RegisterBuiltInContributors();
        }

        protected override void OnStart()
        {
            base.OnStart();
            AddHandle(UserPermissionsChangedEvent.AddListener(HandleUserPermissionsChanged));

            // Own server-meta boot here — do not call from Tile or other domains.
            if (InstanceFinder.IsServerStarted)
            {
                LoadServerMeta();
            }
        }

        public bool LoadServerMeta()
        {
            if (_serverMetaLoaded)
            {
                return true;
            }

            // Defensive: contributors must exist before restore (Awake normally registers them).
            if (_contributors.Count == 0)
            {
                RegisterBuiltInContributors();
            }

            _store.TryLoad(PersistencePaths.ServerMetaPermissions, out PersistenceEnvelope envelope);
            RestoreServerMeta(envelope);
            _serverMetaLoaded = true;
            return true;
        }

        public bool SaveServerMeta()
        {
            PersistenceEnvelope envelope = CaptureServerMeta();
            return _store.TrySave(PersistencePaths.ServerMetaPermissions, envelope, overwrite: true);
        }

        public bool AppendRoundHistory(RoundHistoryEntry entry)
        {
            return RoundHistoryStore.Append(entry);
        }

        public void RegisterContributor(IPersistenceContributor contributor)
        {
            if (contributor == null || _contributors.Any(existing => existing.ContributorId == contributor.ContributorId))
            {
                return;
            }

            _contributors.Add(contributor);
        }

        public bool SaveStationTemplate(string templateName, bool overwrite) => SaveStationTemplate(templateName, overwrite, out _);

        /// <summary>
        /// Saves the station under <paramref name="templateName"/>, or, for an official map in a player build, as the
        /// user's copy of it (<see cref="StationMaps.SaveTarget"/>). <paramref name="savedAs"/> is the reference written.
        /// </summary>
        public bool SaveStationTemplate(string templateName, bool overwrite, out string savedAs)
        {
            savedAs = null;
            if (IsRestoringStationTemplate || _incompleteStationRestore) return false;
            StationMapFile target = StationMaps.Current().SaveTarget(templateName);
            if (MapManifest.IsManifest(target.Name))
            {
                Log.Warning(this, "{templateName} is the official map list's name; save the map under another", Logs.Generic, templateName);
                return false;
            }

            PersistenceEnvelope envelope = CaptureStationTemplate(withLineage: !target.IsOfficial);
            bool saved = _store.TrySave(target.StorePath, envelope, overwrite);
            if (saved)
            {
                savedAs = target.Reference;
                StationTemplateSaved?.Invoke(savedAs);
            }
            return saved;
        }

        /// <summary>
        /// The station as Save would write it now, as JSON, without writing anything: a bug report bundle
        /// carries the current map with unsaved edits and leaves the saved file alone.
        /// </summary>
        public string CaptureStationTemplateJson(string templateName)
        {
            if (IsRestoringStationTemplate || _incompleteStationRestore) return null;
            return UnityEngine.JsonUtility.ToJson(CaptureStationTemplate(withLineage: true));
        }

        public bool LoadStationTemplate(string templateName)
        {
            // Sync / EditMode path — no frame yields (can freeze Editor on MetaStation-scale maps).
            return LoadStationTemplateInternal(templateName, timeSlice: false);
        }

        public UniTask<bool> LoadStationTemplateAsync(string templateName) =>
            LoadStationTemplateInternalAsync(templateName, timeSlice: true);

        public bool LoadMostRecentStationTemplate()
        {
            string templateName = GetMostRecentTemplateName();
            if (string.IsNullOrEmpty(templateName))
            {
                Log.Warning(this, "No station templates found to load");
                return false;
            }

            return LoadStationTemplate(templateName);
        }

        public async UniTask<bool> LoadMostRecentStationTemplateAsync()
        {
            string templateName = GetMostRecentTemplateName();
            if (string.IsNullOrEmpty(templateName))
            {
                Log.Warning(this, "No station templates found to load");
                return false;
            }

            return await LoadStationTemplateAsync(templateName);
        }

        private bool LoadStationTemplateInternal(string templateName, bool timeSlice)
        {
            if (!TryLoadEnvelope(templateName, out StationMapFile file, out PersistenceEnvelope envelope))
            {
                return false;
            }

            if (IsRestoringStationTemplate) return false;
            IsRestoringStationTemplate = true;
            _incompleteStationRestore = true;
            try
            {
                RestoreStationTemplate(envelope, file.Reference, timeSlice);
                _incompleteStationRestore = false;
                _lineage = LineageOf(file, envelope);
                StationTemplateLoaded?.Invoke(file.Reference);
                return true;
            }
            finally { IsRestoringStationTemplate = false; }
        }

        private async UniTask<bool> LoadStationTemplateInternalAsync(string templateName, bool timeSlice)
        {
            if (!TryLoadEnvelope(templateName, out StationMapFile file, out PersistenceEnvelope envelope))
            {
                return false;
            }

            if (IsRestoringStationTemplate) return false;
            IsRestoringStationTemplate = true;
            _incompleteStationRestore = true;
            try
            {
                await RestoreStationTemplateAsync(envelope, file.Reference, timeSlice);
                _incompleteStationRestore = false;
                _lineage = LineageOf(file, envelope);
                StationTemplateLoaded?.Invoke(file.Reference);
                return true;
            }
            finally { IsRestoringStationTemplate = false; }
        }

        public bool StationTemplateExists(string templateName) => StationMaps.Current().TryResolve(templateName, out _);

        /// <summary>The reference of every official and user map (<see cref="StationMapFile.Reference"/>), by name.</summary>
        public IReadOnlyList<string> ListStationTemplates()
        {
            // Testers import shared maps by dropping a zip into the user maps folder.
            MapFileSharing.ImportDroppedArchives();

            return StationMaps.Current().Files().Select(file => file.Reference).OrderBy(name => name).ToList();
        }

        /// <summary>
        /// Every station map with its class from the official map list (<see cref="MapManifest"/>), official
        /// stations first, then dev maps, then user maps.
        /// </summary>
        public IReadOnlyList<MapListing> ListStationMaps()
        {
            MapFileSharing.ImportDroppedArchives();
            return StationMaps.Current(_mapFiles).Listings();
        }

        /// <summary>
        /// A map editor's New Map starts a map that descends from nothing, so the last loaded file's unread chunks and
        /// lineage don't follow it into its first save.
        /// </summary>
        public void ForgetCarriedStationChunks()
        {
            _carriedChunks.Remove(PersistenceLayer.StationTemplate);
            _lineage = null;
        }

        /// <summary>Every contributor the game registers. Their providers resolve subsystems only when called.</summary>
        public static IEnumerable<IPersistenceContributor> CreateBuiltInContributors()
        {
            yield return new TileMapPersistenceContributor(() => SubSystems.Get<TileSubSystem>());
            yield return new MapInfoPersistenceContributor(() => SubSystems.Get<TileSubSystem>());
            yield return new AreaPersistenceContributor(
                () => SubSystems.Get<AreaSubSystem>(),
                () => SubSystems.Get<TileSubSystem>());
            yield return new SpawnPointPersistenceContributor(() => SubSystems.Get<TileSubSystem>());
            yield return new GasMarkerPersistenceContributor(() => SubSystems.Get<TileSubSystem>());
            yield return new LiquidPersistenceContributor();
            yield return new GasCloudPersistenceContributor();
            yield return new PermissionsPersistenceContributor(() => SubSystems.Get<PermissionSubSystem>());
        }

        /// <summary>
        /// The chunks of <paramref name="envelope"/> that none of <paramref name="contributors"/> reads, in file order.
        /// </summary>
        public static List<PersistenceChunk> UnreadChunks(
            PersistenceEnvelope envelope,
            IEnumerable<IPersistenceContributor> contributors)
        {
            // The lineage chunk is the subsystem's own: stamped on load, written into user maps only.
            var read = new HashSet<string>(contributors.Select(contributor => contributor.ContributorId)) { MapLineage.ContributorId };
            return envelope?.chunks?.Where(chunk => chunk != null && !read.Contains(chunk.contributorId)).ToList()
                ?? new List<PersistenceChunk>();
        }

        /// <summary>
        /// A new envelope with each contributor's captured payload, in load order, then the carried chunks unchanged.
        /// A contributor's own chunk wins over a carried one with the same id.
        /// </summary>
        public static PersistenceEnvelope BuildEnvelope(
            string envelopeType,
            IEnumerable<IPersistenceContributor> contributors,
            IEnumerable<PersistenceChunk> carried)
        {
            var envelope = new PersistenceEnvelope
            {
                schemaVersion = PersistenceEnvelope.CurrentSchemaVersion,
                envelopeType = envelopeType,
                createdAt = DateTime.UtcNow.ToString("o"),
                gameVersion = UnityEngine.Application.version,
            };

            foreach (IPersistenceContributor contributor in contributors)
            {
                object payload = contributor.Capture();
                if (payload == null)
                {
                    continue;
                }

                envelope.chunks.Add(new PersistenceChunk
                {
                    contributorId = contributor.ContributorId,
                    payloadJson = JsonUtility.ToJson(payload),
                });
            }

            foreach (PersistenceChunk chunk in carried ?? Enumerable.Empty<PersistenceChunk>())
            {
                if (envelope.chunks.All(existing => existing.contributorId != chunk.contributorId))
                {
                    envelope.chunks.Add(chunk);
                }
            }

            return envelope;
        }

        private void RegisterBuiltInContributors()
        {
            foreach (IPersistenceContributor contributor in CreateBuiltInContributors())
            {
                RegisterContributor(contributor);
            }
        }

        private void CarryUnreadChunks(PersistenceEnvelope envelope, PersistenceLayer layer) =>
            _carriedChunks[layer] = UnreadChunks(envelope, GetContributors(layer));

        /// <summary>
        /// The payload of the loaded station template's <paramref name="contributorId"/> chunk when no contributor reads
        /// it (saves carry it unchanged), or null.
        /// </summary>
        public string CarriedTemplatePayload(string contributorId) =>
            CarriedChunks(PersistenceLayer.StationTemplate)?.FirstOrDefault(chunk => chunk.contributorId == contributorId)?.payloadJson;

        private IEnumerable<PersistenceChunk> CarriedChunks(PersistenceLayer layer) =>
            _carriedChunks.TryGetValue(layer, out List<PersistenceChunk> carried) ? carried : null;

        private void HandleUserPermissionsChanged(ref EventContext context, in UserPermissionsChangedEvent e)
        {
            if (!InstanceFinder.IsServerStarted)
            {
                return;
            }

            SaveServerMeta();
        }

        private PersistenceEnvelope CaptureServerMeta()
        {
            OnBeforeCapture?.Invoke(PersistenceLayer.ServerMeta);
            return BuildEnvelope(PersistenceEnvelope.ServerMetaType, GetContributors(PersistenceLayer.ServerMeta),
                CarriedChunks(PersistenceLayer.ServerMeta));
        }

        private void RestoreServerMeta(PersistenceEnvelope envelope)
        {
            OnBeforeRestore?.Invoke(PersistenceLayer.ServerMeta);
            CarryUnreadChunks(envelope, PersistenceLayer.ServerMeta);

            var context = new PersistenceContext
            {
                IsTemplateRestore = false,
                TemplateName = string.Empty,
            };

            foreach (IPersistenceContributor contributor in GetContributors(PersistenceLayer.ServerMeta))
            {
                object payload = null;
                if (envelope?.chunks != null)
                {
                    PersistenceChunk chunk = envelope.chunks.FirstOrDefault(
                        candidate => candidate.contributorId == contributor.ContributorId);

                    if (!string.IsNullOrEmpty(chunk?.payloadJson))
                    {
                        payload = contributor.DeserializePayload(chunk.payloadJson);
                    }
                }

                contributor.Restore(payload, context);
            }

            OnAfterRestore?.Invoke(PersistenceLayer.ServerMeta);
        }

        /// <param name="withLineage">A user map records what it was based on; an official file never does.</param>
        private PersistenceEnvelope CaptureStationTemplate(bool withLineage)
        {
            OnBeforeCapture?.Invoke(PersistenceLayer.StationTemplate);
            IEnumerable<PersistenceChunk> carried = CarriedChunks(PersistenceLayer.StationTemplate) ?? Enumerable.Empty<PersistenceChunk>();
            if (withLineage && _lineage != null)
                carried = carried.Append(_lineage.ToChunk());
            return BuildEnvelope(PersistenceEnvelope.StationTemplateType, GetContributors(PersistenceLayer.StationTemplate), carried);
        }

        /// <summary>An official map's lineage is its own file's bytes; a user map keeps the lineage it was saved with.</summary>
        private MapLineage LineageOf(StationMapFile file, PersistenceEnvelope envelope)
        {
            if (!file.IsOfficial)
                return MapLineage.From(envelope);
            string sha = StationMaps.Current(_mapFiles).OfficialSha256(file.Official.id);
            return MapLineage.Of(file.Official.id, sha, UnityEngine.Application.version);
        }

        private void RestoreStationTemplate(PersistenceEnvelope envelope, string templateName, bool timeSlice)
        {
            IEnumerator routine = RestoreStationTemplateRoutine(envelope, templateName, timeSlice);
            while (routine.MoveNext())
            {
            }
        }

        private async UniTask RestoreStationTemplateAsync(
            PersistenceEnvelope envelope,
            string templateName,
            bool timeSlice)
        {
            IEnumerator routine = RestoreStationTemplateRoutine(envelope, templateName, timeSlice);
            while (routine.MoveNext())
                await UniTask.Yield();
        }

        private IEnumerator RestoreStationTemplateRoutine(
            PersistenceEnvelope envelope,
            string templateName,
            bool timeSlice)
        {
            // Nothing before schema 3 compared versions, so an older build loaded a newer map silently.
            LastLoadedSchemaVersion = envelope.schemaVersion;
            if (PersistenceEnvelope.IsNewerThanThisBuild(envelope.schemaVersion))
            {
                Log.Warning(this, "Station template {templateName} was saved by a newer version (schema {saved}, this build reads {current}); some settings may be missing",
                    Logs.Important, templateName, envelope.schemaVersion, PersistenceEnvelope.CurrentSchemaVersion);
            }

            OnBeforeRestore?.Invoke(PersistenceLayer.StationTemplate);
            CarryUnreadChunks(envelope, PersistenceLayer.StationTemplate);

            // Direct notify — WorldReadiness is DDOL and may not have bound to OnBeforeRestore yet
            // when Persistence lives on the Online hub.
            if (SubSystems.TryGet(out WorldReadiness.WorldReadinessSubSystem readinessBefore))
            {
                readinessBefore.NotifyStationTemplateRestoreBeginning();
            }

            var context = new PersistenceContext
            {
                IsTemplateRestore = true,
                TemplateName = templateName,
            };

            TileMap map = SubSystems.TryGet(out TileSubSystem tileSystem) ? tileSystem.CurrentMap : null;

            // APCs spawn mid-tile-placement and would flood against an incomplete map (missing
            // chunks look like empty space). Defer flood until every contributor has finished.
            if (SubSystems.TryGet(out AreaSubSystem areaSubSystem))
            {
                areaSubSystem.BeginDeferredAreaFlood();
            }

            WorldSimSuspension.Scope simsPaused = WorldSimSuspension.Begin("station template restore");

            map?.BeginBulkMutation();

            try
            {
                foreach (IPersistenceContributor contributor in GetContributors(PersistenceLayer.StationTemplate))
                {
                    PersistenceChunk chunk = envelope.chunks?.FirstOrDefault(
                        candidate => candidate.contributorId == contributor.ContributorId);

                    if (chunk == null || string.IsNullOrEmpty(chunk.payloadJson))
                    {
                        continue;
                    }

                    object payload = contributor.DeserializePayload(chunk.payloadJson);

                    if (contributor.ContributorId == TileMapPersistenceContributor.ContributorIdValue
                        && payload is SavedTileMap savedTileMap
                        && map != null)
                    {
                        IEnumerator load = map.LoadRoutine(
                            savedTileMap,
                            invokeMapLoadedEvent: false,
                            yieldFrames: timeSlice);
                        while (load.MoveNext())
                            yield return load.Current;
                        continue;
                    }

                    contributor.Restore(payload, context);
                }
            }
            finally
            {
                map?.EndBulkMutation();

                simsPaused.Dispose();

                if (SubSystems.TryGet(out AreaSubSystem areaAfterRestore))
                {
                    areaAfterRestore.EndDeferredAreaFlood();
                }
            }

            OnAfterRestore?.Invoke(PersistenceLayer.StationTemplate);

            if (SubSystems.TryGet(out WorldReadiness.WorldReadinessSubSystem readinessAfter))
            {
                readinessAfter.NotifyTileMapLoaded();
            }
        }

        private bool TryLoadEnvelope(string templateName, out StationMapFile file, out PersistenceEnvelope envelope)
        {
            envelope = null;
            if (!StationMaps.Current().TryResolve(templateName, out file))
            {
                Log.Warning(this, "No station template found for {templateName} in the official or user maps", Logs.Generic, templateName);
                return false;
            }

            // Files in the official folder load as they are: the shipped maps are converted there, and the scenario
            // fixtures copied into it still stand on classic walls.
            bool convertWalls = !file.StorePath.StartsWith(PersistencePaths.OfficialMaps + "/", StringComparison.Ordinal);
            if (_store.TryLoad(file.StorePath, out envelope))
            {
                if (convertWalls)
                    envelope = DualGridMapConversion.ForLoading(envelope, file.Name);
                return true;
            }

            // A map from before envelopes (the legacy Tilemaps format).
            if (LocalStorage.TryReadRaw(file.StorePath, out string rawJson)
                && LegacyTileMapMigrator.TryWrapLegacyJson(rawJson, file.Name, out envelope))
            {
                if (convertWalls)
                    envelope = DualGridMapConversion.ForLoading(envelope, file.Name);
                return true;
            }

            Log.Warning(this, "Station template {templateName} is not a map", Logs.Generic, templateName);
            envelope = null;
            return false;
        }

        private IEnumerable<IPersistenceContributor> GetContributors(PersistenceLayer layer)
        {
            return _contributors
                .Where(contributor => contributor.Layer == layer)
                .OrderBy(contributor => contributor.LoadOrder);
        }

        /// <summary>The map written last, official or user. The official map list is not a map.</summary>
        private static string GetMostRecentTemplateName()
        {
            return StationMaps.Current().Files()
                .OrderByDescending(file => LocalStorage.GetLastWriteTimeUtc(file.StorePath))
                .Select(file => file.Reference)
                .FirstOrDefault();
        }
    }
}
