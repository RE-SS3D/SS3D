using System.Collections.Generic;
using SS3D.Rendering.URP;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Vision
{
    /// <summary>
    /// What the T-ray scanner shows (<c>fov.md</c> §6b; /tg/ <c>t_ray_scan</c>, <c>orange(3)</c>): the cable, pipes and
    /// disposal laid under the floor within three tiles of the eye, diagonals included. Read from the tile map's own
    /// meshes, so a run hidden under an intact floor (its renderer off on a host, <c>forceRenderingOff</c> on a remote
    /// client) is found all the same; the plating itself is not shown.
    /// </summary>
    public sealed class TRayRevealSet
    {
        /// <summary>Tiles each way from the eye's tile, counting diagonals: /tg/'s default <c>t_ray_scan</c> distance.</summary>
        public const int Reach = 3;

        /// <summary>The layers under the floor that a T-ray shows (<see cref="TileUnderfloorVisibility"/>'s, less the plating).</summary>
        public static readonly TileLayer[] Layers =
        {
            TileLayer.Wire,
            TileLayer.Disposal,
            TileLayer.PipeLeft,
            TileLayer.PipeMiddle,
            TileLayer.PipeRight,
        };

        private readonly VisionMeshCache _cache = new();
        private readonly Dictionary<Vector2Int, PlacedTileObject[]> _tiles = new();
        private readonly List<PlacedTileObject> _found = new();
        private readonly HashSet<PlacedTileObject> _seen = new();
        private readonly List<MeshFilter> _scratch = new();
        private readonly System.Func<PlacedTileObject, IReadOnlyList<MeshFilter>> _filters;

        public TRayRevealSet() => _filters = Filters;

        /// <summary>Fills <paramref name="list"/> with the runs under the tiles within <see cref="Reach"/> of <paramref name="center"/>.</summary>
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
                    if (!_tiles.TryGetValue(cell, out PlacedTileObject[] runs))
                    {
                        runs = Read(map, cell);
                        _tiles.Add(cell, runs);
                    }

                    for (int i = 0; i < runs.Length; i++)
                    {
                        if (_seen.Add(runs[i]))
                            _cache.Add(runs[i], _filters, true, validate, list);
                    }
                }
            }
        }

        /// <summary>The runs under one tile, read from the map once until it changes.</summary>
        private PlacedTileObject[] Read(TileMap map, Vector2Int cell)
        {
            Vector3 world = new(cell.x, 0f, cell.y);
            _found.Clear();
            for (int i = 0; i < Layers.Length; i++)
            {
                if (map.TryGetTileLocation(Layers[i], world, out ITileLocation location)
                    && location.TryGetPlacedObject(out PlacedTileObject placed)
                    && placed != null)
                    _found.Add(placed);
            }

            return _found.Count == 0 ? System.Array.Empty<PlacedTileObject>() : _found.ToArray();
        }

        /// <summary>Forgets cached renderers, for when the map's objects changed.</summary>
        public void Forget()
        {
            _cache.Forget();
            _tiles.Clear();
        }

        private IReadOnlyList<MeshFilter> Filters(PlacedTileObject placed)
        {
            placed.GetComponentsInChildren(true, _scratch);
            return _scratch;
        }
    }
}
