using System.Collections.Generic;
using SS3D.Rendering.URP;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Vision
{
    /// <summary>
    /// The draws of each placed tile object that meson or T-ray vision shows (<c>fov.md</c> §6a, §6b): its meshes,
    /// submeshes, world matrices and source materials, read once, so a tile step only copies them. Station structure
    /// doesn't move, and the whole cache is forgotten when the map changes; a mesh swapped by adjacency without a map
    /// change is caught by <c>validate</c>, which the caller passes on its once-a-second refresh only, since every check
    /// is a native call and a tile step adds a few hundred entries.
    /// </summary>
    internal sealed class VisionMeshCache
    {
        private readonly Dictionary<PlacedTileObject, Entry[]> _entries = new();
        private readonly List<Entry> _scratch = new();
        private readonly List<Material> _materials = new();

        public void Forget() => _entries.Clear();

        /// <summary>Adds the draws of <paramref name="filters"/>' renderers, read once per <paramref name="owner"/>.</summary>
        public void Add(PlacedTileObject owner, System.Func<PlacedTileObject, IReadOnlyList<MeshFilter>> filters, bool withMaterials,
            bool validate, VisionDrawList list)
        {
            if (!_entries.TryGetValue(owner, out Entry[] entries) || (validate && IsStale(entries)))
            {
                entries = Read(filters(owner), withMaterials);
                _entries[owner] = entries;
            }

            for (int i = 0; i < entries.Length; i++)
            {
                Entry entry = entries[i];
                // One native call: the objects outlive the cache (a removal changes the map, which forgets it).
                if (entry.GameObject.activeInHierarchy)
                    list.Add(entry.Mesh, entry.SubMesh, entry.Matrix, entry.Source);
            }
        }

        private static bool IsStale(Entry[] entries)
        {
            for (int i = 0; i < entries.Length; i++)
            {
                if (entries[i].SubMesh == 0 && (entries[i].Filter == null || entries[i].Filter.sharedMesh != entries[i].Mesh))
                    return true;
            }

            return false;
        }

        private Entry[] Read(IReadOnlyList<MeshFilter> filters, bool withMaterials)
        {
            _scratch.Clear();
            for (int f = 0; f < filters.Count; f++)
            {
                MeshFilter filter = filters[f];
                Mesh mesh = filter != null ? filter.sharedMesh : null;
                if (mesh == null || !filter.TryGetComponent(out MeshRenderer renderer))
                    continue;

                if (withMaterials)
                    renderer.GetSharedMaterials(_materials);
                Matrix4x4 matrix = filter.transform.localToWorldMatrix;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    Material source = withMaterials && _materials.Count > 0 ? _materials[Mathf.Min(sub, _materials.Count - 1)] : null;
                    _scratch.Add(new Entry { Filter = filter, GameObject = filter.gameObject, Mesh = mesh, SubMesh = sub, Matrix = matrix, Source = source });
                }
            }

            return _scratch.ToArray();
        }

        private struct Entry
        {
            public MeshFilter Filter;
            public GameObject GameObject;
            public Mesh Mesh;
            public int SubMesh;
            public Matrix4x4 Matrix;
            public Material Source;
        }
    }
}
