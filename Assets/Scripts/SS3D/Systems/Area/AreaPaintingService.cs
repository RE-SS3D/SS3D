using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Area
{
    /// <summary>
    /// Authoritative tile membership edits on the station. Geometry never repartitions an authored map. A shuttle's rooms are
    /// never painted: they follow its APCs (<see cref="AreaFloodFillService"/>), and are neither saved nor relinked here.
    /// </summary>
    public sealed class AreaPaintingService
    {
        private readonly TileMap _map;
        private readonly ITileQueryService _query;
        private readonly AreaRegistry _registry;
        private readonly IReadOnlyList<IAreaApcOrigin> _apcs;
        public bool HasAuthoredAreas { get; set; }
        public event Action Changed;

        public AreaPaintingService(TileMap map, ITileQueryService query, AreaRegistry registry, IReadOnlyList<IAreaApcOrigin> apcs)
        {
            _map = map;
            _query = query;
            _registry = registry;
            _apcs = apcs;
        }

        /// <summary>Whether <paramref name="apc"/> powers the painted room it stands in, instead of flooding its own.</summary>
        public bool IsInPaintedRoom(IAreaApcOrigin apc) => HasAuthoredAreas && !IsAboard(apc);

        /// <summary>Whether <paramref name="apc"/> is on a shuttle.</summary>
        public bool IsAboard(IAreaApcOrigin apc) => apc != null && IsLive(apc) && apc.OriginTile.MapId != _map.MapId;

        public SavedAreaRecord[] CaptureRecords()
        {
            List<SavedAreaRecord> result = new();
            foreach (AreaRecord room in _registry.GetAllAreas())
            {
                if (IsAboard(room.Apc) || (room.Apc == null && !HasAuthoredAreas)) continue;
                result.Add(new SavedAreaRecord
                {
                    id = room.Id.Value, authored = HasAuthoredAreas, noApc = room.Apc == null,
                    displayName = room.DisplayName, parentTag = room.ParentTag,
                    ambienceProfileId = room.AmbienceProfileId,
                    lightProfileId = room.LightProfileId,
                    apcWorldPosition = room.Apc != null ? _query.TileToWorld(room.Apc.OriginTile) : Vector3.zero,
                    hasDepartmentalLightTint = room.HasDepartmentalLightTint,
                    departmentalLightTint = room.DepartmentalLightTint,
                    defaultRequiredAccessBits = room.DefaultRequiredAccess.Value,
                    lightingSwitchOn = room.LightingSwitchOn, needsNoPower = room.NeedsNoPower,
                    aiAccess = room.AiAccess,
                });
            }
            return result.ToArray();
        }

        public void RestoreRecords(IReadOnlyList<SavedAreaRecord> saved, bool authored = false)
        {
            _registry.Clear();
            HasAuthoredAreas = authored || (saved != null && saved.Any(room => room.authored));
            if (saved == null) return;
            foreach (SavedAreaRecord room in saved)
            {
                if (room.id == AreaId.None) continue;
                _registry.Register(new AreaRecord
                {
                    Id = new AreaId(room.id), DisplayName = room.displayName,
                    ParentTag = AreaDepartments.Normalize(room.parentTag),
                    AmbienceProfileId = room.ambienceProfileId,
                    LightProfileId = LightProfiles.Normalize(room.lightProfileId),
                    HasDepartmentalLightTint = room.hasDepartmentalLightTint,
                    DepartmentalLightTint = room.departmentalLightTint,
                    DefaultRequiredAccess = new IdAccess.AccessMask(room.defaultRequiredAccessBits),
                    LightingSwitchOn = room.lightingSwitchOn, NeedsNoPower = room.needsNoPower,
                    AiAccess = room.aiAccess,
                });
                _registry.EnsureNextIdAbove(room.id);
            }
            if (HasAuthoredAreas)
            {
                HashSet<ushort> used = new();
                foreach (TileChunk chunk in _map.GetAllChunks())
                    for (int y = 0; y < TileConstants.ChunkSize; y++)
                        for (int x = 0; x < TileConstants.ChunkSize; x++)
                        {
                            ushort id = chunk.GetAreaId(x, y);
                            TileCoord coord = _query.WorldToTile(chunk.GetWorldPosition(x, y), _map.MapId);
                            if (id != AreaId.None && AreaBoundaryEvaluator.IsTurfWall(_query, coord))
                                chunk.SetAreaId(x, y, AreaId.None);
                            else used.Add(id);
                        }
                foreach (AreaRecord room in _registry.GetAllAreas().ToArray())
                    if (!used.Contains(room.Id.Value)) _registry.Unregister(room.Id);
                RefreshApcLinks();
            }
        }

        public bool TryPaint(ushort target, IReadOnlyList<Vector2Int> tiles, out AreaPaintChange change, out string error)
        {
            change = null;
            error = null;
            AreaRecord targetRoom = null;
            if (target != AreaId.None && !_registry.TryGet(new AreaId(target), out targetRoom))
            { error = "Select an existing room first."; return false; }
            if (IsAboard(targetRoom?.Apc))
            { error = "That room is on a shuttle. Select one of the station's."; return false; }
            if (tiles == null || tiles.Count == 0 || tiles.Count > 4096)
            { error = "Paint between 1 and 4096 tiles per stroke."; return false; }
            Dictionary<Vector2Int, ushort> before = new();
            Dictionary<Vector2Int, ushort> after = new();
            foreach (Vector2Int tile in tiles)
            {
                TileCoord coord = new(_map.MapId, tile);
                // Erasing needs no floor: a room whose floor was deleted first could otherwise never be erased.
                if (target != AreaId.None && !AreaBoundaryEvaluator.IsWalkable(_query, coord)) continue;
                _map.TryGetAreaId(coord, out ushort old);
                if (old == target) continue;
                before[tile] = old;
                after[tile] = target;
            }
            if (after.Count == 0) { error = target == AreaId.None ? "There is no room to erase there." : "No room tiles changed. Paint floor or door tiles."; return false; }
            // Reject only conflicts this stroke creates or grows. A room that already shares APCs
            // (an APC placed into it later) must not lock every other stroke on the map.
            Dictionary<ushort, int> apcsBefore = CountApcsPerRoom(null);
            foreach (KeyValuePair<ushort, int> room in CountApcsPerRoom(after))
            {
                if (room.Value < 2 || room.Value <= apcsBefore.GetValueOrDefault(room.Key)) continue;
                error = $"A room can have only one APC, and this stroke would put {room.Value} in {RoomName(room.Key)}. "
                    + "Paint the APCs into separate rooms.";
                return false;
            }
            // Only retire rooms affected by this stroke. Keep partial rooms and the paint target.
            List<AreaRecord> removed = RetireRoomsWithoutFloor(
                new HashSet<ushort>(before.Values.Where(id => id != AreaId.None && id != target)), before, after);
            change = new AreaPaintChange(this, before, after, HasAuthoredAreas, removed);
            change.Redo();
            return true;
        }

        /// <summary>
        /// Gives each cell its room (0 for none) in one step that undoes, whatever stood there before, and retires a room left
        /// with no floor. For the map editor's range moves, which carry rooms with the cells; call it once the floors stand
        /// where they are going. False when nothing changed.
        /// </summary>
        public bool TryAssign(IReadOnlyDictionary<Vector2Int, ushort> rooms, out AreaPaintChange change)
        {
            change = null;
            Dictionary<Vector2Int, ushort> before = new();
            Dictionary<Vector2Int, ushort> after = new();
            foreach (KeyValuePair<Vector2Int, ushort> room in rooms)
            {
                _map.TryGetAreaId(new TileCoord(_map.MapId, room.Key), out ushort old);
                if (old == room.Value) continue;
                before[room.Key] = old;
                after[room.Key] = room.Value;
            }
            if (after.Count == 0) return false;
            List<AreaRecord> removed = RetireRoomsWithoutFloor(
                new HashSet<ushort>(before.Values.Where(id => id != AreaId.None)), before, after);
            change = new AreaPaintChange(this, before, after, HasAuthoredAreas, removed);
            change.Redo();
            return true;
        }

        /// <summary>
        /// The <paramref name="candidates"/> that keep no walkable tile once <paramref name="after"/> lands, unregistered by the
        /// change. Their leftover tiles (APC origins on walls) are cleared in the same step.
        /// </summary>
        private List<AreaRecord> RetireRoomsWithoutFloor(HashSet<ushort> candidates,
            Dictionary<Vector2Int, ushort> before, Dictionary<Vector2Int, ushort> after)
        {
            Dictionary<ushort, List<Vector2Int>> remaining = new();
            HashSet<ushort> roomsWithFloor = new();
            foreach (TileChunk chunk in _map.GetAllChunks())
                for (int y = 0; y < TileConstants.ChunkSize; y++)
                    for (int x = 0; x < TileConstants.ChunkSize; x++)
                    {
                        TileCoord coord = _query.WorldToTile(chunk.GetWorldPosition(x, y), _map.MapId);
                        ushort id = after.TryGetValue(coord.Grid, out ushort next) ? next : chunk.GetAreaId(x, y);
                        if (!candidates.Contains(id)) continue;
                        if (!remaining.TryGetValue(id, out List<Vector2Int> list)) remaining[id] = list = new();
                        list.Add(coord.Grid);
                        if (AreaBoundaryEvaluator.IsWalkable(_query, coord)) roomsWithFloor.Add(id);
                    }
            List<AreaRecord> removed = new();
            foreach (ushort id in candidates)
            {
                if (roomsWithFloor.Contains(id) || !_registry.TryGet(new AreaId(id), out AreaRecord room)) continue;
                removed.Add(room);
                // APC origin tiles on walls may still carry the old default id; clear those too.
                if (remaining.TryGetValue(id, out List<Vector2Int> residual))
                    foreach (Vector2Int tile in residual) { before[tile] = id; after[tile] = AreaId.None; }
            }
            return removed;
        }

        /// <summary>Live APCs per room, reading <paramref name="overrides"/> before the map's current membership.</summary>
        private Dictionary<ushort, int> CountApcsPerRoom(IReadOnlyDictionary<Vector2Int, ushort> overrides)
        {
            Dictionary<ushort, int> counts = new();
            foreach (IAreaApcOrigin apc in _apcs)
            {
                if (!IsLive(apc) || IsAboard(apc)) continue;
                TileCoord coord = GetApcMembershipTile(apc);
                if (overrides == null || !overrides.TryGetValue(coord.Grid, out ushort id)) _map.TryGetAreaId(coord, out id);
                if (id != AreaId.None) counts[id] = counts.GetValueOrDefault(id) + 1;
            }
            return counts;
        }

        private string RoomName(ushort id) =>
            _registry.TryGet(new AreaId(id), out AreaRecord room) && !string.IsNullOrWhiteSpace(room.DisplayName)
                ? room.DisplayName : "one room";

        /// <summary>A despawned APC is Unity-null but still a live C# reference; it must not claim a room.</summary>
        private static bool IsLive(IAreaApcOrigin apc) => apc is not UnityEngine.Object unityObject || unityObject;

        public TileCoord GetApcMembershipTile(IAreaApcOrigin apc) => AreaDeviceTileResolver.GetApcRoomTile(apc, _query);

        public string NextRoomName()
        {
            HashSet<string> names = new(_registry.GetAllAreas().Select(room => room.DisplayName?.Trim() ?? ""), StringComparer.OrdinalIgnoreCase);
            int number = 1;
            while (names.Contains($"Room {number}")) number++;
            return $"Room {number}";
        }

        public void RefreshApcLinks()
        {
            foreach (AreaRecord record in _registry.GetAllAreas()) if (!IsAboard(record.Apc)) record.Apc = null;
            foreach (IAreaApcOrigin apc in _apcs) if (IsLive(apc) && !IsAboard(apc)) apc.SetMultipleApcsInArea(false);
            foreach (IAreaApcOrigin apc in _apcs)
            {
                if (!IsLive(apc) || IsAboard(apc) || !_map.TryGetAreaId(GetApcMembershipTile(apc), out ushort id) ||
                    !_registry.TryGet(new AreaId(id), out AreaRecord record)) continue;
                if (record.Apc != null)
                {
                    record.Apc.SetMultipleApcsInArea(true);
                    apc.SetMultipleApcsInArea(true);
                }
                else record.Apc = apc;
            }
            _registry.RefreshApcLookup();
        }

        public void NotifyChanged()
        {
            RefreshApcLinks();
            Changed?.Invoke();
        }

        private void SetMembership(IReadOnlyDictionary<Vector2Int, ushort> values, bool authored, IReadOnlyList<AreaRecord> removed, bool undo)
        {
            if (undo) foreach (AreaRecord room in removed) _registry.Register(room);
            foreach (KeyValuePair<Vector2Int, ushort> pair in values)
                _map.TrySetAreaId(new TileCoord(_map.MapId, pair.Key), pair.Value);
            if (!undo) foreach (AreaRecord room in removed) _registry.Unregister(room.Id);
            HasAuthoredAreas = authored;
            NotifyChanged();
        }

        public sealed class AreaPaintChange
        {
            private readonly AreaPaintingService _owner;
            private readonly Dictionary<Vector2Int, ushort> _before, _after;
            private readonly bool _wasAuthored;
            private readonly IReadOnlyList<AreaRecord> _removed;
            internal AreaPaintChange(AreaPaintingService owner, Dictionary<Vector2Int, ushort> before,
                Dictionary<Vector2Int, ushort> after, bool wasAuthored, IReadOnlyList<AreaRecord> removed)
            { _owner = owner; _before = before; _after = after; _wasAuthored = wasAuthored; _removed = removed; }
            public void Undo() => _owner.SetMembership(_before, _wasAuthored, _removed, true);
            public void Redo() => _owner.SetMembership(_after, true, _removed, false);
        }
    }
}
