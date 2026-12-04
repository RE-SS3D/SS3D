using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Construction
{
    /// <summary>
    /// The 2021 wall panel meshes (WallPanels.fbx, from the classic SS3D walls) by name, with the material they use.
    /// Built by <c>WallPanelSetup</c>. Pieces are modelled for the classic 2.07 m wall; <see cref="WallPanels"/>
    /// stretches them to RE:SS3D's taller walls.
    /// </summary>
    public sealed class WallPanelPieces : ScriptableObject
    {
        [SerializeField]
        private Mesh[] _meshes = System.Array.Empty<Mesh>();

        [SerializeField]
        private Material _material;

        private Dictionary<string, Mesh> _byName;

        public Material Material => _material;

        public Mesh Find(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            if (_byName == null)
            {
                _byName = new Dictionary<string, Mesh>();
                foreach (Mesh mesh in _meshes)
                {
                    if (mesh != null)
                    {
                        _byName[mesh.name] = mesh;
                    }
                }
            }

            return _byName.TryGetValue(name, out Mesh found) ? found : null;
        }

#if UNITY_EDITOR
        /// <summary>Editor recipes.</summary>
        public void EditorSet(Mesh[] meshes, Material material)
        {
            _meshes = meshes;
            _material = material;
            _byName = null;
        }
#endif
    }
}
