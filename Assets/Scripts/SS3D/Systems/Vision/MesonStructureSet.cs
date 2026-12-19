using System.Collections.Generic;
using SS3D.Rendering.URP;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using UnityEngine;

namespace SS3D.Systems.Vision
{
    /// <summary>
    /// What meson vision draws (<c>fov.md</c> §6a; /tg/ <c>SEE_TURFS</c> shows turfs, not objects): per tile around the eye
    /// its floor, or the plating where the floor is gone, and walls whole; on a door or window tile only the plating and
    /// its floor parts (an airlock's <see cref="AirlockFloorVisual"/> halves, anything under <see cref="MesonFloorPart"/>). Doors, panes, furniture, machines, pipes, people and items are never in it, so the
    /// picture can't tell whether a hidden door is open or where anything stands. Read from the tile map on the client,
    /// which on a host holds what a covering floor hides too.
    /// </summary>
    public sealed class MesonStructureSet
    {
        /// <summary>How much of a tile's object the picture shows.</summary>
        public enum Part
        {
            /// <summary>Nothing: it isn't structure.</summary>
            None,

            /// <summary>The whole object: a floor, plating, a wall.</summary>
            Whole,

            /// <summary>Only the floor of the tile: the plating, plus an airlock's floor halves or a <see cref="MesonFloorPart"/>.</summary>
            FloorPartsOnly,
        }

        /// <summary>Tiles each way from the eye's tile: /tg/'s view is fifteen across (<c>SQUARE_VIEWPORT_SIZE</c>).</summary>
        public const int Reach = 7;

        private static readonly (PlacedTileObject, bool)[] Empty = new (PlacedTileObject, bool)[0];

        private readonly VisionMeshCache _cache = new();
        private readonly Dictionary<Vector2Int, (PlacedTileObject Placed, bool FloorPartsOnly)[]> _tiles = new();
        private readonly System.Func<PlacedTileObject, IReadOnlyList<MeshFilter>> _whole;
        private readonly System.Func<PlacedTileObject, IReadOnlyList<MeshFilter>> _floorParts;
        private readonly HashSet<PlacedTileObject> _seen = new();
        private readonly List<MeshFilter> _scratch = new();
        private readonly List<MesonFloorPart> _parts = new();
        private readonly List<AirlockFloorVisual> _airlockFloors = new();

        public MesonStructureSet()
        {
            _whole = Whole;
            _floorParts = FloorParts;
        }

        /// <summary>What the picture shows of an object on the Turf layer, by what kind of thing it is.</summary>
        public static Part Classify(TileObjectGenericType type, bool blocksVision, bool isWindow)
        {
            switch (type)
            {
                case TileObjectGenericType.Floor:
                case TileObjectGenericType.Plenum:
                    return Part.Whole;
                case TileObjectGenericType.Wall:
                    // A window or a glass panel is a Wall in the tile map, but /tg/ draws it as an object on a floor turf.
                    return blocksVision && !isWindow ? Part.Whole : Part.FloorPartsOnly;
                case TileObjectGenericType.Door:
                    return Part.FloorPartsOnly;
                default:
                    return Part.None;
            }
        }

        /// <summary>Fills <paramref name="list"/> with the structure on the tiles within <see cref="Reach"/> of <paramref name="center"/>.</summary>
        public void Build(TileMap map, Vector2Int center, VisionDrawList list, bool validate = false)
        {
            list.Clear();
            _seen.Clear();
            if (map == null)
                return;

            for (int x = center.x - Reach; x <= center.x + Reach; x++)
            {
                for (int y = center.y - Reach; y <= center.y + Reach; y++)
                {
                    Vector2Int cell = new(x, y);
                    if (!_tiles.TryGetValue(cell, out (PlacedTileObject Placed, bool FloorPartsOnly)[] shown))
                    {
                        shown = Read(map, cell);
                        _tiles.Add(cell, shown);
                    }

                    for (int i = 0; i < shown.Length; i++)
                    {
                        if (shown[i].Placed != null && _seen.Add(shown[i].Placed))
                            AddMeshes(shown[i].Placed, shown[i].FloorPartsOnly, validate, list);
                    }
                }
            }
        }

        /// <summary>What one tile shows, read from the map once until it changes.</summary>
        private static (PlacedTileObject Placed, bool FloorPartsOnly)[] Read(TileMap map, Vector2Int cell)
        {
            Vector3 world = new(cell.x, 0f, cell.y);
            PlacedTileObject top = null;
            bool floorPartsOnly = false;
            bool covered = false;
            if (TryGetPlaced(map, TileLayer.Turf, world, out PlacedTileObject turf))
            {
                TileObjectSo tile = turf.tileObjectSO;
                Part part = Classify(tile.genericType, tile.blocksVision, tile.IsWindow);
                covered = part == Part.Whole;
                if (part != Part.None)
                {
                    top = turf;
                    floorPartsOnly = part == Part.FloorPartsOnly;
                }
            }

            // No floor or wall on top (a door, a window, a bare tile): the plating (Plenum) is its floor.
            PlacedTileObject plating = null;
            if (!covered && TryGetPlaced(map, TileLayer.Plenum, world, out PlacedTileObject plenum))
                plating = plenum;

            if (top == null && plating == null)
                return Empty;

            return new[] { (top, floorPartsOnly), (plating, false) };
        }

        /// <summary>Forgets cached renderers, for when the map's objects changed.</summary>
        public void Forget()
        {
            _cache.Forget();
            _tiles.Clear();
        }

        private static bool TryGetPlaced(TileMap map, TileLayer layer, Vector3 world, out PlacedTileObject placed)
        {
            placed = null;
            return map.TryGetTileLocation(layer, world, out ITileLocation location)
                && location.TryGetPlacedObject(out placed)
                && placed != null
                && placed.tileObjectSO != null;
        }

        private void AddMeshes(PlacedTileObject placed, bool floorPartsOnly, bool validate, VisionDrawList list) =>
            _cache.Add(placed, floorPartsOnly ? _floorParts : _whole, false, validate, list);

        private IReadOnlyList<MeshFilter> Whole(PlacedTileObject placed)
        {
            placed.GetComponentsInChildren(true, _scratch);
            return _scratch;
        }

        private IReadOnlyList<MeshFilter> FloorParts(PlacedTileObject placed)
        {
            _scratch.Clear();
            placed.GetComponentsInChildren(true, _parts);
            for (int i = 0; i < _parts.Count; i++)
                _scratch.AddRange(_parts[i].GetComponentsInChildren<MeshFilter>(true));

            // An airlock builds its floor halves at run time, under its AirlockFloorVisual.
            placed.GetComponentsInChildren(true, _airlockFloors);
            for (int i = 0; i < _airlockFloors.Count; i++)
                _scratch.AddRange(_airlockFloors[i].GetComponentsInChildren<MeshFilter>(true));
            return _scratch;
        }
    }
}
