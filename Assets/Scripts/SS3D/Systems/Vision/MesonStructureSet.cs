using System.Collections.Generic;
using SS3D.Rendering.URP;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Vision
{
    /// <summary>
    /// What meson vision draws (<c>fov.md</c> §6a; /tg/ <c>SEE_TURFS</c> shows turfs, not objects): per tile around the eye
    /// its floor, or the plating where the floor is gone, and walls whole; on a door or window tile only its floor parts
    /// (<see cref="MesonFloorPart"/>). Doors, panes, furniture, machines, pipes, people and items are never in it, so the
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

            /// <summary>Only what sits under <see cref="MesonFloorPart"/>: an airlock's or a window's floor.</summary>
            FloorPartsOnly,
        }

        /// <summary>Tiles each way from the eye's tile: /tg/'s view is fifteen across (<c>SQUARE_VIEWPORT_SIZE</c>).</summary>
        public const int Reach = 7;

        private readonly Dictionary<PlacedTileObject, MeshFilter[]> _filters = new();
        private readonly HashSet<PlacedTileObject> _seen = new();
        private readonly List<MeshFilter> _scratch = new();
        private readonly List<MesonFloorPart> _parts = new();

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
        public void Build(TileMap map, Vector2Int center, VisionDrawList list)
        {
            list.Clear();
            _seen.Clear();
            if (map == null)
                return;

            for (int x = center.x - Reach; x <= center.x + Reach; x++)
            {
                for (int y = center.y - Reach; y <= center.y + Reach; y++)
                {
                    Vector3 world = new(x, 0f, y);
                    bool hasFloor = false;
                    if (TryGetPlaced(map, TileLayer.Turf, world, out PlacedTileObject turf))
                    {
                        TileObjectSo tile = turf.tileObjectSO;
                        Part part = Classify(tile.genericType, tile.blocksVision, tile.IsWindow);
                        hasFloor = part != Part.None;
                        if (part != Part.None && _seen.Add(turf))
                            AddMeshes(turf, part == Part.FloorPartsOnly, list);
                    }

                    // No floor turf: the plating (Plenum) is the top of this tile.
                    if (!hasFloor && TryGetPlaced(map, TileLayer.Plenum, world, out PlacedTileObject plenum) && _seen.Add(plenum))
                        AddMeshes(plenum, false, list);
                }
            }
        }

        /// <summary>Forgets cached renderers, for when the map's objects changed.</summary>
        public void Forget() => _filters.Clear();

        private static bool TryGetPlaced(TileMap map, TileLayer layer, Vector3 world, out PlacedTileObject placed)
        {
            placed = null;
            return map.TryGetTileLocation(layer, world, out ITileLocation location)
                && location.TryGetPlacedObject(out placed)
                && placed != null
                && placed.tileObjectSO != null;
        }

        private void AddMeshes(PlacedTileObject placed, bool floorPartsOnly, VisionDrawList list)
        {
            if (!_filters.TryGetValue(placed, out MeshFilter[] filters))
            {
                _scratch.Clear();
                if (floorPartsOnly)
                {
                    placed.GetComponentsInChildren(true, _parts);
                    for (int i = 0; i < _parts.Count; i++)
                        _scratch.AddRange(_parts[i].GetComponentsInChildren<MeshFilter>(true));
                }
                else
                {
                    placed.GetComponentsInChildren(true, _scratch);
                }

                filters = _scratch.ToArray();
                _filters[placed] = filters;
            }

            for (int i = 0; i < filters.Length; i++)
                AddFilter(filters[i], null, list);
        }

        /// <summary>Adds every submesh of an active filter that has a renderer; with <paramref name="materials"/>, each takes its source material.</summary>
        internal static void AddFilter(MeshFilter filter, List<Material> materials, VisionDrawList list)
        {
            if (filter == null || !filter.gameObject.activeInHierarchy)
                return;

            Mesh mesh = filter.sharedMesh;
            if (mesh == null || !filter.TryGetComponent(out MeshRenderer renderer))
                return;

            Matrix4x4 matrix = filter.transform.localToWorldMatrix;
            if (materials != null)
                renderer.GetSharedMaterials(materials);

            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                Material source = materials != null && materials.Count > 0 ? materials[Mathf.Min(sub, materials.Count - 1)] : null;
                list.Add(mesh, sub, matrix, source);
            }
        }
    }
}
