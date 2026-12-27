using UnityEngine;

namespace SS3D.Systems.Tile.FloorVisuals
{
    /// <summary>
    /// On a mesh of a floor with a device sunk into it: shows the floor with the device's hole in it, and keeps the whole mesh
    /// to put back (<see cref="FloorCutout"/>, which adds it).
    /// </summary>
    internal sealed class CutFloor : MonoBehaviour
    {
        private FloorCutout _by;
        private Mesh _whole;
        private Mesh _cut;

        /// <summary>
        /// A floor that joins its neighbours (carpet) changed its shape: cut the new one. Call it after the floor's turn is
        /// set as well as its mesh.
        /// </summary>
        public static void MeshChanged(MeshFilter filter)
        {
            if (filter.TryGetComponent(out CutFloor floor) && floor._by != null)
                floor.Cut(floor._by);
        }

        public void Cut(FloorCutout by)
        {
            MeshFilter filter = GetComponent<MeshFilter>();
            if (_cut == null || filter.sharedMesh != _cut)
                _whole = filter.sharedMesh;

            _by = by;
            _cut = FloorCutMeshes.Get(_whole, by.Shape, by.Outline, by.transform.worldToLocalMatrix * transform.localToWorldMatrix);
            if (_cut != null)
                filter.sharedMesh = _cut;
        }

        public void Restore(FloorCutout by)
        {
            if (_by != by)
                return;

            MeshFilter filter = GetComponent<MeshFilter>();
            if (_cut != null && filter.sharedMesh == _cut)
                filter.sharedMesh = _whole;

            _by = null;
            _whole = null;
            _cut = null;
        }
    }
}
