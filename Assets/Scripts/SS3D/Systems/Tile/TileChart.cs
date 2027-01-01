using System;
using System.Collections.Generic;
using Coimbra;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// One plane with every map's tiles on it, for what is drawn from a single texture of tiles (gas, scorch): the station
    /// keeps its own coordinates, and each shuttle has a block of whole chunks to the right of it. A tile keeps its place while its
    /// shuttle flies, so nothing is rewritten for that; shaders turn a drawn point back to its tile (<c>TileChart.hlsl</c>).
    /// <para>
    /// Every peer lays out its own. A block moves when chunks are added, so nothing on the wire may be in chart coordinates,
    /// and what is written by them is written again when <see cref="Version"/> moves.
    /// </para>
    /// </summary>
    public sealed class TileChart
    {
        /// <summary>How many shuttles shaders look at: the arrays' length in <c>TileChart.hlsl</c>.</summary>
        public const int MaxPublished = 8;

        private const int ChunkSize = TileConstants.ChunkSize;

        /// <summary>Where nothing is ever drawn.</summary>
        private static readonly Vector3 Nowhere = new(-1e5f, 0f, -1e5f);

        private static readonly int CountId = Shader.PropertyToID("_SS3DChartCount");
        private static readonly int PoseId = Shader.PropertyToID("_SS3DChartPose");
        private static readonly int RectId = Shader.PropertyToID("_SS3DChartRect");
        private static readonly int OffsetId = Shader.PropertyToID("_SS3DChartOffset");
        private static readonly int FloorId = Shader.PropertyToID("_SS3DChartFloor");
        private static readonly int FloorBoundsId = Shader.PropertyToID("_SS3DChartFloorBounds");
        private static readonly int EdgeId = Shader.PropertyToID("_SS3DChartEdge");

        private readonly TileMapRegistry _maps;
        private readonly Vector4[] _poses = new Vector4[MaxPublished];
        private readonly Vector4[] _rects = new Vector4[MaxPublished];
        private readonly Vector4[] _offsets = new Vector4[MaxPublished];
        private readonly List<TileMap> _shuttles = new();
        private List<Block> _blocks = new();
        private List<Block> _laid = new();
        private int _seen = -1;
        private int _version;
        private Texture2D _floor;
        private int _floorVersion = -1;
        private int _floorLayout = -1;
        private bool _published;

        public TileChart(TileMapRegistry maps)
        {
            _maps = maps;
        }

        /// <summary>Moves on when a tile's place on the chart may have changed.</summary>
        public int Version
        {
            get
            {
                Refresh();
                return _version;
            }
        }

        /// <summary>The shuttles' places, in order of map id.</summary>
        public IReadOnlyList<Block> Blocks
        {
            get
            {
                Refresh();
                return _blocks;
            }
        }

        /// <summary>From this tile on (x) the chart is the shuttles'. <see cref="int.MaxValue"/> without any.</summary>
        public int Edge => Blocks.Count > 0 ? _blocks[0].Tiles.xMin - ChunkSize / 2 : int.MaxValue;

        /// <summary>The next read lays it out again, whatever the maps' versions say.</summary>
        public void Invalidate() => _seen = -1;

        /// <summary>Where a map's own coordinates start on the chart; false for one that isn't there or has no tiles yet.</summary>
        public bool TryGetOffset(int mapId, out Vector2Int offset)
        {
            offset = default;
            if (mapId == TileMapRegistry.StationId)
                return true;

            Refresh();
            for (int i = 0; i < _blocks.Count; i++)
            {
                if (_blocks[i].MapId != mapId)
                    continue;

                offset = _blocks[i].Offset;
                return true;
            }

            return false;
        }

        /// <summary>
        /// Where the chunk of <paramref name="mapId"/> that starts at <paramref name="origin"/> is on the chart. False for a
        /// chunk outside the map's block, and for one of the station's that lies among the blocks (nothing is built there).
        /// </summary>
        public bool TryPlaceChunk(int mapId, Vector2Int origin, out Vector2Int placed)
        {
            placed = origin;
            if (mapId == TileMapRegistry.StationId)
                return origin.x < Edge;

            Refresh();
            for (int i = 0; i < _blocks.Count; i++)
            {
                if (_blocks[i].MapId != mapId)
                    continue;

                placed = origin + _blocks[i].Offset;
                return _blocks[i].Tiles.Contains(placed);
            }

            return false;
        }

        /// <summary>A position in a map's own coordinates, on the chart; far from everything for one that has no place there.</summary>
        public Vector3 Place(int mapId, Vector3 position)
        {
            if (mapId == TileMapRegistry.StationId)
                return position.x < Edge ? position : Nowhere;

            return TryGetOffset(mapId, out Vector2Int offset) ? position + new Vector3(offset.x, 0f, offset.y) : Nowhere;
        }

        /// <summary>Tells the shaders where the shuttles are now. Each shuttle calls it once it has moved; the last one's call holds.</summary>
        public void Publish()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                return;

            int count = Mathf.Min(Blocks.Count, MaxPublished);
            if (count == 0)
            {
                Unpublish();
                return;
            }

            for (int i = 0; i < count; i++)
            {
                Block block = _blocks[i];
                _maps.TryGet(block.MapId, out TileMap map);
                Vector3 position = map.Frame.ToWorld(Vector3.zero);
                Vector3 forward = map.Frame.ToWorld(Quaternion.identity) * Vector3.forward;
                _poses[i] = new Vector4(position.x, position.z, forward.z, forward.x);
                _rects[i] = new Vector4(block.Tiles.xMin, block.Tiles.yMin, block.Tiles.xMax, block.Tiles.yMax);
                _offsets[i] = new Vector4(block.Offset.x, block.Offset.y, 0f, 0f);
            }

            _published = true;
            Shader.SetGlobalFloat(CountId, count);
            Shader.SetGlobalVectorArray(PoseId, _poses);
            Shader.SetGlobalVectorArray(RectId, _rects);
            Shader.SetGlobalVectorArray(OffsetId, _offsets);
            Shader.SetGlobalFloat(EdgeId, Edge - 0.5f);
            PublishFloor();
        }

        /// <summary>The shaders draw as if there were no shuttles.</summary>
        public void Unpublish()
        {
            if (!_published)
                return;

            _published = false;
            Shader.SetGlobalFloat(CountId, 0f);
            Shader.SetGlobalTexture(FloorId, Texture2D.blackTexture);
            _floor.Dispose(true);
            _floor = null;
        }

        /// <summary>One texel per tile of the shuttles' part: 1 where the hull has floor. A hole in it shows the station's space.</summary>
        private void PublishFloor()
        {
            int version = 0;
            RectInt area = _blocks[0].Tiles;
            foreach (Block block in _blocks)
            {
                version += _maps.TryGet(block.MapId, out TileMap map) ? map.StructureVersion : 0;
                area.SetMinMax(Vector2Int.Min(area.min, block.Tiles.min), Vector2Int.Max(area.max, block.Tiles.max));
            }

            if (_floor != null && version == _floorVersion && _version == _floorLayout)
                return;

            (_floorVersion, _floorLayout) = (version, _version);
            if (_floor == null || _floor.width != area.width || _floor.height != area.height)
            {
                _floor.Dispose(true);
                _floor = new Texture2D(area.width, area.height, TextureFormat.R8, false, true)
                {
                    name = "TileChartFloor",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave,
                };
            }

            byte[] floors = new byte[area.width * area.height];
            foreach (Block block in _blocks)
            {
                if (!_maps.TryGet(block.MapId, out TileMap map))
                    continue;

                foreach (Vector2Int tile in block.Tiles.allPositionsWithin)
                {
                    Vector2Int own = tile - block.Offset;
                    if (TileMapRegistry.HasFloor(map, new Vector3(own.x, 0f, own.y)))
                        floors[(tile.y - area.yMin) * area.width + tile.x - area.xMin] = byte.MaxValue;
                }
            }

            _floor.SetPixelData(floors, 0);
            _floor.Apply(false);
            Shader.SetGlobalTexture(FloorId, _floor);
            Shader.SetGlobalVector(FloorBoundsId, new Vector4(area.xMin, area.yMin, area.width, area.height));
        }

        private void Refresh()
        {
            int version = _maps.StructureVersion;
            if (version == _seen)
                return;

            _seen = version;
            LayOut();
            if (Same(_laid, _blocks))
                return;

            (_blocks, _laid) = (_laid, _blocks);
            _version++;
        }

        /// <summary>A column of blocks with an empty chunk between any two, and between them and the station.</summary>
        private void LayOut()
        {
            _laid.Clear();
            _shuttles.Clear();
            foreach (TileMap map in _maps.All)
            {
                if (map != null && !map.Frame.IsWorld)
                    _shuttles.Add(map);
            }

            if (_shuttles.Count == 0)
                return;

            _shuttles.Sort((a, b) => a.MapId.CompareTo(b.MapId));
            Vector2Int next = _maps.TryGet(TileMapRegistry.StationId, out TileMap station) && TryGetBounds(station, out RectInt built)
                ? new Vector2Int(built.xMax + ChunkSize, built.yMin)
                : Vector2Int.zero;

            foreach (TileMap map in _shuttles)
            {
                if (!TryGetBounds(map, out RectInt own))
                    continue;

                _laid.Add(new Block(map.MapId, next - own.min, new RectInt(next, own.size)));
                next.y += own.height + ChunkSize;
            }
        }

        /// <summary>The tiles the map's chunks cover. False for a map with none.</summary>
        public static bool TryGetBounds(TileMap map, out RectInt bounds)
        {
            Vector2Int min = new(int.MaxValue, int.MaxValue);
            Vector2Int max = new(int.MinValue, int.MinValue);
            foreach (TileChunkRef chunk in map.GetChunkRefs())
            {
                Vector2Int origin = chunk.ChunkKey * ChunkSize;
                min = Vector2Int.Min(min, origin);
                max = Vector2Int.Max(max, origin + new Vector2Int(ChunkSize, ChunkSize));
            }

            bounds = default;
            if (min.x > max.x)
                return false;

            bounds.SetMinMax(min, max);
            return true;
        }

        private static bool Same(List<Block> a, List<Block> b)
        {
            if (a.Count != b.Count)
                return false;

            for (int i = 0; i < a.Count; i++)
            {
                if (!a[i].Equals(b[i]))
                    return false;
            }

            return true;
        }

        /// <summary>One shuttle's place: its own tile (x, z) is at that plus <see cref="Offset"/>, inside <see cref="Tiles"/>.</summary>
        public readonly struct Block : IEquatable<Block>
        {
            public Block(int mapId, Vector2Int offset, RectInt tiles)
            {
                MapId = mapId;
                Offset = offset;
                Tiles = tiles;
            }

            public int MapId { get; }

            /// <summary>Whole chunks.</summary>
            public Vector2Int Offset { get; }

            /// <summary>The tiles it takes on the chart.</summary>
            public RectInt Tiles { get; }

            public bool Equals(Block other) => MapId == other.MapId && Offset == other.Offset && Tiles.Equals(other.Tiles);

            public override bool Equals(object obj) => obj is Block other && Equals(other);

            public override int GetHashCode() => HashCode.Combine(MapId, Offset, Tiles);
        }
    }
}
