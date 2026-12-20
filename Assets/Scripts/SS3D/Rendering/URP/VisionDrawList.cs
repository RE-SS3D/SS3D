using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// Meshes a vision pass draws itself with instancing (systems/fov.md, meson and T-ray): grouped by mesh, submesh and
    /// the material they came from, so each group is one instanced draw. Filled by the vision system when what it shows
    /// changes, not every frame; the passes only read it.
    /// </summary>
    public sealed class VisionDrawList
    {
        /// <summary>Most instances one <c>DrawMeshInstanced</c> takes.</summary>
        public const int MaxInstancesPerDraw = 1023;

        private readonly Dictionary<(Mesh Mesh, int SubMesh, Material Source), Batch> _byKey = new();
        private readonly List<Batch> _batches = new();
        private readonly List<Batch> _spare = new();

        /// <summary>The groups to draw this frame, each with at least one instance.</summary>
        public IReadOnlyList<Batch> Batches => _batches;

        public int InstanceCount { get; private set; }

        public void Clear()
        {
            for (int i = 0; i < _batches.Count; i++)
            {
                _batches[i].Count = 0;
                _spare.Add(_batches[i]);
            }

            _batches.Clear();
            _byKey.Clear();
            InstanceCount = 0;
        }

        /// <summary>Adds one draw of <paramref name="mesh"/>'s <paramref name="subMesh"/> at <paramref name="matrix"/>.</summary>
        public void Add(Mesh mesh, int subMesh, Matrix4x4 matrix, Material source = null)
        {
            if (mesh == null || subMesh < 0 || subMesh >= mesh.subMeshCount)
                return;

            var key = (mesh, subMesh, source);
            if (!_byKey.TryGetValue(key, out Batch batch))
            {
                batch = TakeSpare();
                batch.Mesh = mesh;
                batch.SubMesh = subMesh;
                batch.Source = source;
                _byKey.Add(key, batch);
                _batches.Add(batch);
            }

            batch.Append(matrix);
            InstanceCount++;
        }

        private Batch TakeSpare()
        {
            if (_spare.Count == 0)
                return new Batch();

            Batch batch = _spare[_spare.Count - 1];
            _spare.RemoveAt(_spare.Count - 1);
            return batch;
        }

        /// <summary>One mesh, submesh and source material, at many places.</summary>
        public sealed class Batch
        {
            public Mesh Mesh;
            public int SubMesh;

            /// <summary>The material the mesh draws with in the scene, read for its palette; null when the pass ignores it.</summary>
            public Material Source;

            public Matrix4x4[] Matrices = new Matrix4x4[16];
            public int Count;

            internal void Append(Matrix4x4 matrix)
            {
                if (Count == Matrices.Length)
                    System.Array.Resize(ref Matrices, Matrices.Length * 2);

                Matrices[Count++] = matrix;
            }
        }
    }
}
