#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using Coimbra;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.FloorVisuals;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Area
{
    /// <summary>
    /// Client/host-only floor corner stripes driven by departmental area tint + per-tile area ids.
    /// </summary>
    public sealed class AreaFloorStripeView : MonoBehaviour, ISessionScoped
    {
        /// <summary>The one live view, or null before cold start.</summary>
        public static AreaFloorStripeView Instance { get; private set; }

        private AreaSubSystem _areaSubSystem;
        private Transform _root;
        private readonly List<GameObject> _spawned = new();
        private readonly Dictionary<Color, Material> _materialsByTint = new();
        private bool _subscribed;
        private Vector2Int? _lastAoiCell;
        private int _drawnMaps;

        StateScope ISessionScoped.Scope => StateScope.Session;

        ResetExpect ISessionScoped.Expect => ResetExpect.Clears;

        /// <summary>
        /// The view subscribes to the session's <see cref="AreaSubSystem"/>; once subscribed it never looked again, so the
        /// next session kept the last one's. Unbinding here lets <see cref="Update"/> bind the next one.
        /// </summary>
        int ISessionScoped.ResetScopedState()
        {
            int found = _spawned.Count;
            Unbind();
            _subscribed = false;
            _areaSubSystem = null;
            _lastAoiCell = null;
            ClearSpawned();
            return found;
        }

        private void Awake()
        {
            Instance = this;
            SessionScope.Register(this);
        }

        private void OnDestroy()
        {
            SessionScope.Unregister(this);
            if (Instance == this)
                Instance = null;
        }

        private void OnEnable()
        {
            TryBind();
        }

        private void Update()
        {
            if (!_subscribed)
                TryBind();
            else if (TileAoiVisibility.TryGetLocalHashGridCell(out Vector2Int cell)
                     && (!_lastAoiCell.HasValue || _lastAoiCell.Value != cell))
            {
                _lastAoiCell = cell;
                Rebuild();
            }
            else if (MapCount() != _drawnMaps)
            {
                Rebuild(); // a shuttle's rooms can arrive before the shuttle
            }
        }

        private void OnDisable()
        {
            Unbind();
            ClearSpawned();
        }

        private void TryBind()
        {
            if (!SubSystems.TryGet(out AreaSubSystem areaSubSystem))
                return;

            _areaSubSystem = areaSubSystem;
            if (_subscribed)
                return;

            _areaSubSystem.FloorVisualCache.OnDirty += Rebuild;
            _subscribed = true;
            Rebuild();
        }

        private void Unbind()
        {
            if (!_subscribed || _areaSubSystem == null)
                return;

            _areaSubSystem.FloorVisualCache.OnDirty -= Rebuild;
            _subscribed = false;
        }

        private void EnsureRoot()
        {
            if (_root != null)
                return;

            var go = new GameObject("AreaFloorStripes");
            _root = go.transform;
            _root.SetParent(transform, false);
        }

        private void Rebuild()
        {
            ClearSpawned();
            EnsureRoot();
            _drawnMaps = MapCount();

            if (_areaSubSystem == null)
                return;

            AreaFloorVisualCache cache = _areaSubSystem.FloorVisualCache;
            Texture2D texture = FloorVisualMesh.GetStripeCornerTexture();
            if (texture == null)
                return;

            foreach (KeyValuePair<TileCoord, ushort[]> pair in cache.AllChunks)
            {
                Vector2Int chunkKey = pair.Key.Grid;
                TileMap map = TileMaps.MapWithId(pair.Key.MapId);
                bool aboard = pair.Key.MapId != TileMapRegistry.StationId;
                // A shuttle is small and comes and goes by itself, so its stripes are always there.
                if (aboard ? map == null : !TileAoiVisibility.IsChunkInLocalAoi(chunkKey, TileAoiVisibility.OverlayChunkPad))
                    continue;

                ushort[] ids = pair.Value;
                Vector3 origin = new Vector3(chunkKey.x * TileConstants.ChunkSize, 0f, chunkKey.y * TileConstants.ChunkSize);

                for (int y = 0; y < TileConstants.ChunkSize; y++)
                {
                    for (int x = 0; x < TileConstants.ChunkSize; x++)
                    {
                        ushort areaId = ids[y * TileConstants.ChunkSize + x];
                        if (areaId == AreaId.None || !cache.TryGetTint(areaId, out Color tint))
                            continue;

                        Material material = GetOrCreateMaterial(texture, tint);
                        Vector3 place = origin + new Vector3(x, 0f, y);
                        GameObject stripe = FloorVisualMesh.CreateQuadObject(
                            $"Stripe_{areaId}_{x}_{y}",
                            _root,
                            place,
                            material);
                        if (aboard)
                            map.Frame.Place(stripe.transform, stripe.transform.position, Quaternion.identity);

                        _spawned.Add(stripe);
                    }
                }
            }
        }

        private static int MapCount() => SubSystems.TryGet(out TileSubSystem tiles) ? tiles.Maps.Count : 0;

        private Material GetOrCreateMaterial(Texture2D texture, Color tint)
        {
            if (_materialsByTint.TryGetValue(tint, out Material existing) && existing != null)
                return existing;

            Material material = FloorVisualMesh.CreateCutoutMaterial(texture, tint);
            _materialsByTint[tint] = material;
            return material;
        }

        private void ClearSpawned()
        {
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null)
                    _spawned[i].Dispose(true);
            }

            _spawned.Clear();
        }

        /// <summary>Creates the process-wide view; called by <c>SystemsBootstrap</c> at cold start.</summary>
        public static void EnsureInstance()
        {
            if (Instance != null)
                return;

            var go = new GameObject(nameof(AreaFloorStripeView));
            SessionScope.KeepAcrossScenes(go, typeof(AreaFloorStripeView));
            go.AddComponent<AreaFloorStripeView>();
        }
    }
}
