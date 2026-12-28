using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Area
{
    /// <summary>
    /// Server: what clients were last told of the rooms, so a snapshot goes out only when something in it changed. Rooms are
    /// looked at again on every wall or door that comes or goes, which rarely changes one: a blast sent the whole station's
    /// names, profiles and floors several times a frame, each making every client redo its lights and floor stripes.
    /// </summary>
    public sealed class AreaSentState
    {
        private ushort[] _nameIds;
        private string[] _names;
        private ushort[] _profileIds;
        private string[] _ambience;
        private string[] _lighting;
        private List<(ushort areaId, bool hasTint, Color tint)> _tints;
        private List<(TileCoord chunkKey, ushort[] areaIds)> _chunks;

        /// <summary>Clients know nothing yet, or were told to forget it all: the next snapshots all go out.</summary>
        public void Forget()
        {
            _nameIds = null;
            _profileIds = null;
            _tints = null;
        }

        /// <summary>Whether these names differ from the last ones, which they then are.</summary>
        public bool TakeNames(ushort[] ids, string[] names)
        {
            if (_nameIds != null && _nameIds.AsSpan().SequenceEqual(ids) && _names.SequenceEqual(names))
                return false;

            (_nameIds, _names) = (ids, names);
            return true;
        }

        /// <summary>Whether these ambience and light profiles differ from the last ones, which they then are.</summary>
        public bool TakeProfiles(ushort[] ids, string[] ambience, string[] lighting)
        {
            if (_profileIds != null && _profileIds.AsSpan().SequenceEqual(ids) && _ambience.SequenceEqual(ambience)
                && _lighting.SequenceEqual(lighting))
                return false;

            (_profileIds, _ambience, _lighting) = (ids, ambience, lighting);
            return true;
        }

        /// <summary>
        /// Whether these tints and tile memberships differ from the last ones, which they then are. The lists and their
        /// arrays are kept: hand over copies.
        /// </summary>
        public bool TakeFloors(List<(ushort areaId, bool hasTint, Color tint)> tints,
            List<(TileCoord chunkKey, ushort[] areaIds)> chunks)
        {
            if (_tints != null && _tints.SequenceEqual(tints) && SameChunks(_chunks, chunks))
                return false;

            (_tints, _chunks) = (tints, chunks);
            return true;
        }

        /// <summary>The rooms' tints and every map's chunks' tile memberships as they are now, as copies.</summary>
        public static void ReadFloors(IEnumerable<TileMap> maps, IReadOnlyList<AreaRecord> rooms,
            out List<(ushort areaId, bool hasTint, Color tint)> tints, out List<(TileCoord chunkKey, ushort[] areaIds)> chunks)
        {
            tints = rooms.Select(room => (room.Id.Value, room.HasDepartmentalLightTint, room.DepartmentalLightTint)).ToList();
            chunks = new List<(TileCoord chunkKey, ushort[] areaIds)>();
            foreach (TileMap map in maps)
            foreach (TileChunk chunk in map.GetAllChunks())
            {
                ushort[] areaIds = chunk.CopyAreaIds();
                if (areaIds != null)
                    chunks.Add((new TileCoord(map.MapId, map.GetKey(chunk.GetWorldPosition(0, 0))), areaIds));
            }
        }

        private static bool SameChunks(List<(TileCoord chunkKey, ushort[] areaIds)> last,
            List<(TileCoord chunkKey, ushort[] areaIds)> next)
        {
            if (last.Count != next.Count)
                return false;

            for (int i = 0; i < next.Count; i++)
            {
                if (last[i].chunkKey != next[i].chunkKey || !last[i].areaIds.AsSpan().SequenceEqual(next[i].areaIds))
                    return false;
            }

            return true;
        }
    }
}
