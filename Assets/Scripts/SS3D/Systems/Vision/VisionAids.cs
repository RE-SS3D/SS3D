#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Rendering.URP;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.Tile;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.Vision
{
    /// <summary>
    /// Meson goggles and the T-ray scanner for the local body (<c>fov.md</c> §6a, §6b). Each frame the field of view is on,
    /// it checks what the body wears and carries, rebuilds what the meson and T-ray passes draw when the eye steps onto
    /// another tile or the map changes, and publishes it to <see cref="VisionAidsRenderContext"/>. With neither in use it
    /// publishes nothing to draw, so the passes don't run.
    /// </summary>
    internal sealed class VisionAids
    {
        /// <summary>/tg/ meson <c>LIGHTING_CUTOFF_REAL_LOW</c> 4.5 of 100, tinted 5/15/5: a faint green lift of the dark.</summary>
        private static readonly Vector4 MesonAmbient = new(0.02f, 0.06f, 0.025f, 0f);

        /// <summary>Rebuilds at least this often while in use, for changes the map's version doesn't count.</summary>
        private const float RefreshSeconds = 1f;

        private static readonly int EyewearAmbientId = Shader.PropertyToID("_SS3DEyewearAmbient");
        private static readonly ProfilerMarker MesonMarker = new("Vision.Meson");
        private static readonly ProfilerMarker TRayMarker = new("Vision.TRay");

        private readonly MesonStructureSet _structure = new();
        private readonly TRayRevealSet _tRay = new();
        private readonly List<TRayScanner> _scanners = new();

        private Entity _body;
        private HumanInventory _inventory;
        private bool _carriedDirty = true;
        private bool _wearsMesons;
        private bool _published;

        private Vector2Int _mesonTile = new(int.MinValue, int.MinValue);
        private Vector2Int _tRayTile = new(int.MinValue, int.MinValue);
        private int _mapVersion = -1;
        private TileMap _map;
        private Matrix4x4 _mapPlace;
        private float _mesonBuiltAt;
        private float _tRayBuiltAt;

        /// <summary>True while the local body wears meson goggles (tests, scenarios).</summary>
        public bool MesonActive => VisionAidsRenderContext.MesonActive;

        /// <summary>True while the local body carries a switched-on T-ray scanner (tests, scenarios).</summary>
        public bool TRayActive => VisionAidsRenderContext.TRayActive;

        /// <summary>Called each frame the field of view is on, after sight is worked out.</summary>
        public void Update(Entity body, Vector3 eye)
        {
            Follow(body);
            if (_carriedDirty)
                RefreshCarried();

            bool tRayOn = false;
            for (int i = 0; i < _scanners.Count; i++)
            {
                if (_scanners[i] != null && _scanners[i].IsOn)
                {
                    tRayOn = true;
                    break;
                }
            }

            TileCoord under = TileMaps.TileUnder(eye);
            Vector2Int tile = under.Grid;
            TileMap map = TileMaps.MapWithId(under.MapId);
            int version = map != null ? map.StructureVersion : -1;
            if (version != _mapVersion || map != _map)
            {
                _map = map;
                _mapVersion = version;
                _structure.Forget();
                _tRay.Forget();
                _mesonTile = _tRayTile = new Vector2Int(int.MinValue, int.MinValue);
            }

            // What is drawn is kept where it was in the world, so a shuttle under way needs it again.
            Matrix4x4 place = TileMaps.FrameOf(under.MapId).Matrix;
            bool moved = place != _mapPlace;
            _mapPlace = place;

            float now = Time.unscaledTime;
            if (_wearsMesons && (moved || tile != _mesonTile || now - _mesonBuiltAt > RefreshSeconds))
            {
                using (MesonMarker.Auto())
                    _structure.Build(map, tile, VisionAidsRenderContext.Meson, validate: tile == _mesonTile);
                _mesonTile = tile;
                _mesonBuiltAt = now;
            }

            if (tRayOn && (moved || tile != _tRayTile || now - _tRayBuiltAt > RefreshSeconds))
            {
                using (TRayMarker.Auto())
                    _tRay.Build(map, tile, VisionAidsRenderContext.TRay, validate: tile == _tRayTile);
                _tRayTile = tile;
                _tRayBuiltAt = now;
            }

            Vector3 center = TileMaps.CentreOf(under);
            center.y = StationBounds.DeckHeight;
            VisionAidsRenderContext.PublishMeson(_wearsMesons, center, MesonStructureSet.Reach + 0.5f);
            VisionAidsRenderContext.PublishTRay(tRayOn, center, TRayRevealSet.Reach + 0.5f);
            Shader.SetGlobalVector(EyewearAmbientId, _wearsMesons ? MesonAmbient : Vector4.zero);
            _published = true;

            if (!_wearsMesons)
                _mesonTile = new Vector2Int(int.MinValue, int.MinValue);
            if (!tRayOn)
                _tRayTile = new Vector2Int(int.MinValue, int.MinValue);
        }

        /// <summary>Called when the field of view goes off (no living body, map editor): nothing is drawn.</summary>
        public void Clear()
        {
            Follow(null);
            if (!_published)
                return;

            _published = false;
            VisionAidsRenderContext.PublishMeson(false, Vector3.zero, 0f);
            VisionAidsRenderContext.PublishTRay(false, Vector3.zero, 0f);
            VisionAidsRenderContext.Meson.Clear();
            VisionAidsRenderContext.TRay.Clear();
            Shader.SetGlobalVector(EyewearAmbientId, Vector4.zero);
            _mesonTile = _tRayTile = new Vector2Int(int.MinValue, int.MinValue);
        }

        /// <summary>Whether <paramref name="type"/> holds meson vision when worn there: the Glasses slot only.</summary>
        public static bool GivesMesonVision(ContainerType type, bool isMesonGoggles) => isMesonGoggles && type == ContainerType.Glasses;

        private void Follow(Entity body)
        {
            if (body == _body)
                return;

            if (_inventory != null)
            {
                _inventory.OnContainerContentChanged -= HandleContentChanged;
                _inventory.OnInventoryContainerAdded -= HandleContainerChanged;
                _inventory.OnInventoryContainerRemoved -= HandleContainerChanged;
            }

            _body = body;
            _inventory = body != null ? body.GetComponent<HumanInventory>() : null;
            if (_inventory != null)
            {
                _inventory.OnContainerContentChanged += HandleContentChanged;
                _inventory.OnInventoryContainerAdded += HandleContainerChanged;
                _inventory.OnInventoryContainerRemoved += HandleContainerChanged;
            }

            _carriedDirty = true;
        }

        private void RefreshCarried()
        {
            _carriedDirty = false;
            _wearsMesons = false;
            _scanners.Clear();
            if (_inventory == null)
                return;

            foreach (AttachedContainer container in _inventory.Containers)
            {
                if (container == null)
                    continue;

                foreach (Item item in container.Items)
                {
                    if (item == null)
                        continue;

                    if (GivesMesonVision(container.Type, item.TryGetComponent(out MesonGoggles _)))
                        _wearsMesons = true;

                    // /tg/ scans from any slot of the mob carrying it, never from inside a bag.
                    if (item.TryGetComponent(out TRayScanner scanner))
                        _scanners.Add(scanner);
                }
            }
        }

        private void HandleContentChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type) => _carriedDirty = true;

        private void HandleContainerChanged(AttachedContainer container) => _carriedDirty = true;
    }
}
