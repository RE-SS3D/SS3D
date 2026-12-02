using SS3D.Core;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile.MapEditor.Commands;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Tile.TileMapCreator
{
    /// <summary>
    /// Items sit off the grid, so deleting one raycasts the item under the cursor instead of resolving tile layers.
    /// </summary>
    internal static class ConstructionItemPick
    {
        /// <summary>The placed item under the mouse, if the first thing the ray meets belongs to one.</summary>
        public static bool TryGetItemUnderCursor(Camera camera, out PlacedItemObject item)
        {
            item = null;
            if (camera == null || Mouse.current == null)
                return false;

            Ray ray = camera.ScreenPointToRay(Mouse.current.position.ReadValue());
            if (!Physics.Raycast(ray, out RaycastHit hitInfo, 500f, StationBounds.WithoutCeiling(Physics.DefaultRaycastLayers),
                    QueryTriggerInteraction.Ignore))
                return false;

            item = hitInfo.collider.GetComponentInParent<PlacedItemObject>();
            return item != null;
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
