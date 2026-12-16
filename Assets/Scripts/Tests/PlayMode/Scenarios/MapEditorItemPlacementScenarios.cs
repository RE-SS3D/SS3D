using System.Collections;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.Commands;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>Items the map editor puts down rest on the surface under the cursor instead of sinking into it.</summary>
    [Category(TestCategories.Scenarios)]
    public class MapEditorItemPlacementScenarios : ScenarioFixture
    {
        private static readonly Vector3 Spot = new(-2f, 0f, -1f);

        // Guards: a fire extinguisher (centre pivot) placed on the floor by the map editor stands on it, and undoing a delete puts it back at the pose it had, not lifted again (bug report "Fire Extinguisher Clipping") · Not cheaper because: needs the real prefab's colliders on a live map
        [UnityTest]
        public IEnumerator PlacedCentrePivotItem_RestsOnTheFloor_AndUndoOfADeleteDoesNotLiftItAgain()
        {
            Assert.IsTrue(Physics.Raycast(Spot + (Vector3.up * 2f), Vector3.down, out RaycastHit hit, 4f,
                LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore), "The room has floor here");
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            MapEditorCommandContext ctx = new(tiles.CurrentMap, null, new ConstructionService(tiles.CurrentMap, new TileQueryService(tiles.CurrentMap)))
            {
                AssetResolver = tiles.GetAsset,
            };
            const string name = "FireExtinguisher";

            PlaceItemCommand place = new(name, hit.point, Direction.North, null, 0f, onSurface: true);
            place.Apply(ctx);
            Assert.IsTrue(place.Changed, "The extinguisher is placed");
            yield return Hold(0.3f);

            ItemObjectSo asset = (ItemObjectSo)ctx.ResolveAsset(name);
            PlacedItemObject placed = tiles.CurrentMap.FindItemObject(hit.point, asset);
            Assert.IsNotNull(placed, "The map tracks it");
            Item item = placed.GetComponent<Item>();
            Physics.SyncTransforms();
            float bottom = float.MaxValue;
            foreach (Collider collider in item.NativeColliders)
            {
                bottom = Mathf.Min(bottom, collider.bounds.min.y);
            }

            Assert.GreaterOrEqual(bottom, hit.point.y - 0.01f, "Its colliders sit on the floor, not in it");
            float lifted = item.transform.position.y;
            Assert.Greater(lifted, hit.point.y + 0.1f, "A centre-pivot item is lifted");

            ClearItemCommand clear = new(name, item.transform.position, Direction.North);
            clear.Apply(ctx);
            yield return Hold(0.3f);
            clear.Revert(ctx);
            yield return Hold(0.3f);

            PlacedItemObject restored = tiles.CurrentMap.FindItemObject(hit.point, asset);
            Assert.IsNotNull(restored, "Undo puts it back");
            Assert.AreEqual(lifted, restored.transform.position.y, 0.02f, "Undo restores the pose it had");
        }

        // Guards: undoing a placement takes the item it placed, however far that rolled (an undo of spilled items left one behind) · Not cheaper because: needs a live map's items
        [UnityTest]
        public IEnumerator UndoOfAPlacement_TakesAnItemThatRolledAway()
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            MapEditorCommandContext ctx = new(tiles.CurrentMap, null, new ConstructionService(tiles.CurrentMap, new TileQueryService(tiles.CurrentMap)))
            {
                AssetResolver = tiles.GetAsset,
            };
            PlaceItemCommand place = new("Crowbar", Spot, Direction.North, null, 0f, onSurface: true);
            place.Apply(ctx);
            PlacedItemObject placed = tiles.CurrentMap.FindItemObject(Spot, (ItemObjectSo)ctx.ResolveAsset("Crowbar"));
            Assert.IsNotNull(placed, "The map tracks it");
            placed.transform.position += Vector3.forward * 1.5f;

            place.Revert(ctx);
            yield return WaitFor(() => placed == null, "undo takes it away");
        }
    }
}
