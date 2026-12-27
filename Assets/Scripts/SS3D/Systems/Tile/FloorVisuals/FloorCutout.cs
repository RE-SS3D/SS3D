using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Tile.FloorVisuals
{
    /// <summary>
    /// On a device that sits in the floor (a vent, a scrubber): cuts its outline out of the floor of its tile, so the device
    /// shows inside the hole, and puts the floor back when it goes. Either can arrive first, on the server and on a client: the
    /// device looks for its floor when it starts, and a floor that is laid looks for a device over it
    /// (<see cref="CutUnder"/>). Only what is drawn has the hole; the floor's collider stays whole, so people walk over it.
    /// </summary>
    public sealed class FloorCutout : MonoBehaviour
    {
        [SerializeField]
        [Tooltip("The hole, as a flat mesh on the floor around the device's origin. Its outer edge is used, and must be convex.")]
        private Mesh _shape;

        private readonly List<CutFloor> _floors = new();
        private Vector2[] _outline;

        /// <summary>The hole's corners across the device's own XZ plane, going round.</summary>
        internal Vector2[] Outline => _outline ??= FloorCutMeshes.OutlineOf(_shape);

        internal Mesh Shape => _shape;

        /// <summary>A floor was laid: whatever sinks into it cuts it. <see cref="TileUnderfloorVisibility"/> calls it for every turf.</summary>
        public static void CutUnder(TileMap map, Vector3 cell)
        {
            if (map.TryGetTileLocation(TileLayer.FurnitureBase, cell, out ITileLocation location)
                && location.TryGetPlacedObject(out PlacedTileObject device)
                && device != null
                && device.TryGetComponent(out FloorCutout cutout))
            {
                cutout.Cut();
            }
        }

        private void Start() => Cut();

        private void OnDestroy()
        {
            foreach (CutFloor floor in _floors)
            {
                if (floor != null)
                    floor.Restore(this);
            }
        }

        private void Cut()
        {
            // A dedicated server draws nothing, and a placement ghost stands on no map.
            if (_shape == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null
                || !TryGetComponent(out PlacedTileObject placed) || placed.tileObjectSO == null)
            {
                return;
            }

            TileMap map = TileMaps.MapOf(placed);
            Vector3 cell = new(placed.WorldOrigin.x, 0f, placed.WorldOrigin.y);
            if (map == null || !map.TryGetTileLocation(TileLayer.Turf, cell, out ITileLocation location)
                || !location.TryGetPlacedObject(out PlacedTileObject floor) || floor == null
                || floor.tileObjectSO == null || floor.GenericType != TileObjectGenericType.Floor)
            {
                return;
            }

            foreach (MeshFilter part in floor.GetComponentsInChildren<MeshFilter>(true))
                CutPart(part);
        }

        /// <summary>Cuts one mesh of the floor.</summary>
        internal void CutPart(MeshFilter part)
        {
            if (!part.TryGetComponent(out CutFloor cut))
                cut = part.gameObject.AddComponent<CutFloor>();

            cut.Cut(this);
            if (!_floors.Contains(cut))
                _floors.Add(cut);
        }
    }
}
