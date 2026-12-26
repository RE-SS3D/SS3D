using System;
using System.Collections.Generic;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Client: quads lying flat on things all over the station and its shuttles (footprints, splats of blood), in one mesh.
    /// Each is written in its own map's coordinates, and drawn with that map's place: nothing is written again when a shuttle
    /// moves. One draw a map that has any; quads of a map that isn't there aren't drawn.
    /// </summary>
    internal sealed class MapQuads<T> : IDisposable
        where T : struct
    {
        private const int Corners = 4;
        private const int IndicesEach = 6;

        private const MeshUpdateFlags Quick = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices
                                              | MeshUpdateFlags.DontNotifyMeshUsers;

        private readonly int[] _mapOf;
        private readonly ushort[] _indices;
        private readonly List<int> _maps = new();
        private readonly Mesh _mesh;
        private bool _isRegrouped = true;
        private int _dirtyFrom = int.MaxValue;
        private int _dirtyTo = -1;

        public MapQuads(string name, int most, VertexAttributeDescriptor[] layout)
        {
            _mapOf = new int[most];
            _indices = new ushort[most * IndicesEach];
            Vertices = new T[most * Corners];
            _mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            _mesh.MarkDynamic();
            _mesh.SetVertexBufferParams(Vertices.Length, layout);
            _mesh.SetVertexBufferData(Vertices, 0, 0, Vertices.Length);
            _mesh.SetIndexBufferParams(_indices.Length, IndexFormat.UInt16);
        }

        /// <summary>
        /// Four corners a quad, left to right, then the two past them; all zero for none. Say so (<see cref="Written"/>)
        /// after changing one.
        /// </summary>
        public T[] Vertices { get; }

        public int MapOf(int quad) => _mapOf[quad];

        /// <summary>The corners of <paramref name="quad"/> were written, in the coordinates of a map.</summary>
        public void Written(int quad, int mapId)
        {
            _isRegrouped |= _mapOf[quad] != mapId;
            _mapOf[quad] = mapId;
            _dirtyFrom = Mathf.Min(_dirtyFrom, quad);
            _dirtyTo = Mathf.Max(_dirtyTo, quad);
        }

        public void Erase(int quad)
        {
            Array.Clear(Vertices, quad * Corners, Corners);
            Written(quad, TileMapRegistry.StationId);
        }

        public void Clear()
        {
            Array.Clear(Vertices, 0, Vertices.Length);
            Array.Clear(_mapOf, 0, _mapOf.Length);
            _isRegrouped = true;
            _dirtyFrom = 0;
            _dirtyTo = _mapOf.Length - 1;
        }

        /// <summary>Uploads what changed since the last frame.</summary>
        public void Upload()
        {
            if (_isRegrouped)
            {
                Regroup();
                _isRegrouped = false;
            }

            if (_dirtyTo < _dirtyFrom)
            {
                return;
            }

            int first = _dirtyFrom * Corners;
            _mesh.SetVertexBufferData(Vertices, first, first, (_dirtyTo - _dirtyFrom + 1) * Corners, 0, Quick);
            _dirtyFrom = int.MaxValue;
            _dirtyTo = -1;
        }

        public void Draw(RenderParams render)
        {
            // They lie anywhere on the station: never culled.
            render.worldBounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
            for (int i = 0; i < _maps.Count; i++)
            {
                if (_maps[i] == TileMapRegistry.StationId || TileMaps.MapWithId(_maps[i]) != null)
                {
                    Graphics.RenderMesh(render, _mesh, i, TileMaps.FrameOf(_maps[i]).Matrix);
                }
            }
        }

        public void Dispose() => UnityEngine.Object.Destroy(_mesh);

        // The indices of each map's quads together, a submesh a map.
        private void Regroup()
        {
            _maps.Clear();
            foreach (int map in _mapOf)
            {
                if (!_maps.Contains(map))
                {
                    _maps.Add(map);
                }
            }

            List<SubMeshDescriptor> parts = new(_maps.Count);
            int at = 0;
            foreach (int map in _maps)
            {
                int first = at;
                for (int quad = 0; quad < _mapOf.Length; quad++)
                {
                    if (_mapOf[quad] != map)
                    {
                        continue;
                    }

                    ushort v = (ushort)(quad * Corners);
                    _indices[at++] = v;
                    _indices[at++] = (ushort)(v + 2);
                    _indices[at++] = (ushort)(v + 3);
                    _indices[at++] = v;
                    _indices[at++] = (ushort)(v + 3);
                    _indices[at++] = (ushort)(v + 1);
                }

                parts.Add(new SubMeshDescriptor(first, at - first) { vertexCount = Vertices.Length });
            }

            _mesh.SetIndexBufferData(_indices, 0, 0, _indices.Length, Quick);
            _mesh.SetSubMeshes(parts, Quick);
        }
    }
}
