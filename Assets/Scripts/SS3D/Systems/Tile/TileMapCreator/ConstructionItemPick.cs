using SS3D.Core;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.Commands;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Tile.TileMapCreator
{
    /// <summary>
    /// Items sit off the grid, so placing and deleting one raycasts what is under the cursor instead of resolving tile layers.
    /// </summary>
    internal static class ConstructionItemPick
    {
        /// <summary>The placed item under the mouse, if the first thing the ray meets belongs to one.</summary>
        public static bool TryGetItemUnderCursor(Camera camera, out PlacedItemObject item)
        {
            item = null;
            if (!TryHit(camera, out RaycastHit hitInfo))
                return false;

            item = hitInfo.collider.GetComponentInParent<PlacedItemObject>();
            return item != null;
        }

        /// <summary>
        /// The placed locker under the mouse: its body, its door or something lying in it while it stands open. Null when
        /// there is none.
        /// </summary>
        public static PlacedTileObject LockerUnderCursor(Camera camera)
        {
            GameObject placed = TryHit(camera, out RaycastHit hit) ? MapEditorSetupTracker.FindPlacedRoot(hit.collider.gameObject) : null;
            return StoreItemsCommand.StorageOf(placed) != null ? placed.GetComponent<PlacedTileObject>() : null;
        }

        /// <summary>
        /// Items rest on whatever upward-facing surface is under the cursor (tables, counters, floor),
        /// falling back to the floor plane. Walls and doors block placement.
        /// </summary>
        public static Vector3 PlacementPoint(Camera camera, out bool blocked)
        {
            Vector3 floorPoint = TileHelper.GetPointedPosition(false, camera);
            blocked = false;
            if (!TryHit(camera, out RaycastHit hit))
                return floorPoint;

            PlacedTileObject placed = hit.collider.GetComponentInParent<PlacedTileObject>();
            if (placed != null && placed.tileObjectSO != null
                && placed.GenericType is TileObjectGenericType.Wall or TileObjectGenericType.Door)
            {
                blocked = true;
                return floorPoint;
            }

            // Characters are not surfaces; side faces (table edge, machine front) drop to the floor in front.
            if (hit.collider.GetComponentInParent<SS3D.Systems.Entities.Entity>() != null)
                return floorPoint;

            return hit.normal.y > 0.5f ? hit.point : floorPoint;
        }

        private static bool TryHit(Camera camera, out RaycastHit hit)
        {
            hit = default;
            return camera != null && Mouse.current != null
                && Physics.Raycast(camera.ScreenPointToRay(Mouse.current.position.ReadValue()), out hit, 500f,
                    StationBounds.WithoutCeiling(Physics.DefaultRaycastLayers), QueryTriggerInteraction.Ignore);
        }

        /// <summary>The command that deletes <paramref name="placedItem"/>; undo puts it back at the angle it lay.</summary>
        public static MapEditorCommandDto ClearCommand(PlacedItemObject placedItem)
        {
            // Undo re-places at this direction: take the yaw without the rest pose's own yaw.
            float yaw = placedItem.TryGetComponent(out Item item)
                ? ItemPlacement.YawAtRest(item, placedItem.transform.rotation)
                : placedItem.transform.eulerAngles.y;
            Direction direction = NearestCardinalDirection(yaw);
            return new MapEditorCommandDto
            {
                Kind = MapEditorCommandKind.ClearItem,
                AssetName = placedItem.NameString,
                Position = placedItem.gameObject.transform.position,
                Direction = direction,
                Yaw = Mathf.DeltaAngle(TileHelper.GetRotationAngle(direction), yaw),
            };
        }

        private static Direction NearestCardinalDirection(float yaw) =>
            (Mathf.RoundToInt(yaw / 90f) & 3) switch
            {
                0 => Direction.North,
                1 => Direction.East,
                2 => Direction.South,
                _ => Direction.West,
            };
    }
}
