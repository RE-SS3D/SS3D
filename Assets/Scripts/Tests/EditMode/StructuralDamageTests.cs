using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests
{
    public class StructuralDamageTests
    {
        private List<GameObject> _instantiated;

        [SetUp]
        public void SetUp() => _instantiated = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _instantiated)
                Object.DestroyImmediate(go);
            _instantiated.Clear();
        }

        [TestCase(TileObjectSpecificType.Steel)]
        [TestCase(TileObjectSpecificType.Wood)]
        public void Table_DamageAndDestructionPreserveFloorAndPlenum(TileObjectSpecificType material)
        {
            var context = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 position = new Vector3(8, 0, 8);
            TileMapTestUtilities.PlacePlenum(context, position);
            var floor = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "TestFloor");
            Assert.IsTrue(context.Map.PlaceTileObject(floor, position, Direction.North, true, false, false, out _));
            var table = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, "TableSteel");
            table.genericType = TileObjectGenericType.Table;
            table.specificType = material;
            Assert.IsTrue(context.Map.PlaceTileObject(table, position, Direction.North, true, false, false, out _));
            TileCoord coord = context.Query.WorldToTile(position);
            var service = new StructuralDamageService(context.Query, context.Construction);

            // A table holds DefaultTableMaxIntegrity (16): 6 leaves it Damaged, 5 more Cracked.
            Assert.IsTrue(service.TryApplyStructuralDamage(coord, 6, StructuralDamageSource.Console));
            Assert.IsTrue(service.TryGetIntegrity(coord, out var stage, out _, out _));
            Assert.AreEqual(StructuralIntegrityStage.Damaged, stage);
            Assert.IsTrue(service.TryApplyStructuralDamage(coord, 5, StructuralDamageSource.Console));
            Assert.IsTrue(service.TryGetIntegrity(coord, out stage, out _, out _));
            Assert.AreEqual(StructuralIntegrityStage.Cracked, stage);
            Assert.IsTrue(service.TryApplyStructuralDamage(coord, 35, StructuralDamageSource.Blast));
            Assert.IsFalse(context.Query.TryGetOccupant(coord, TileLayer.FurnitureBase, Direction.North, out _));
            Assert.IsTrue(context.Query.TryGetOccupant(coord, TileLayer.Turf, Direction.North, out _));
            Assert.IsTrue(context.Query.TryGetOccupant(coord, TileLayer.Plenum, Direction.North, out _));
        }

        [Test]
        public void Blast_HitsADraggedLockerWhereItStands_NotWhereItWasPlaced()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 home = new(8, 0, 8);
            Vector3 standing = new(11, 0, 8);
            TileMapTestUtilities.PlacePlenum(context, home);
            TileMapTestUtilities.PlacePlenum(context, standing);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Furniture/Storage/Lockers/Locker.prefab");
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, "Locker", prefab, "EditModeTest_Locker");
            so.structuralDamageEnabled = true;
            Assert.IsTrue(context.Map.PlaceTileObject(so, home, Direction.North, true, false, false, out GameObject go));
            _instantiated.Add(go);
            PlacedTileObject locker = go.GetComponent<PlacedTileObject>();
            Draggable draggable = go.GetComponent<Draggable>();
            TileCoord homeTile = context.Query.WorldToTile(home);
            TileCoord standingTile = context.Query.WorldToTile(standing);
            var service = new StructuralDamageService(context.Query, context.Construction);
            SceneRegistry<Draggable>.Register(draggable);
            try
            {
                Assert.IsTrue(service.TryApplyStructuralDamage(homeTile, 1f, StructuralDamageSource.Blast), "not dragged yet: hit at home");
                float before = locker.IntegrityRemaining;

                go.transform.position = standing + new Vector3(0.3f, 0f, -0.2f);
                Assert.IsFalse(service.TryApplyStructuralDamage(homeTile, 1f, StructuralDamageSource.Blast), "nothing stands at home now");
                Assert.AreEqual(before, locker.IntegrityRemaining, "a blast at its old tile leaves it alone");

                Assert.IsTrue(service.TryApplyStructuralDamage(standingTile, 1f, StructuralDamageSource.Blast));
                Assert.Less(locker.IntegrityRemaining, before, "a blast where it stands hits it");

                service.TryApplyStructuralDamage(standingTile, 1000f, StructuralDamageSource.Blast);
                Assert.IsFalse(context.Query.TryGetOccupant(homeTile, TileLayer.FurnitureBase, Direction.North, out _),
                    "destroyed, it comes off the tile it is registered on");
            }
            finally
            {
                SceneRegistry<Draggable>.Unregister(draggable);
            }
        }

        /// <summary>A canister's casing is a <see cref="BreakableDevice"/>, which a blast finds by another path than a locker.</summary>
        [Test]
        public void Blast_HitsADraggedCanisterWhereItStands_NotWhereItWasPlaced()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 home = new(8, 0, 8);
            Vector3 standing = new(11, 0, 8);
            TileMapTestUtilities.PlacePlenum(context, home);
            TileMapTestUtilities.PlacePlenum(context, standing);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Canisters/CanisterPlasma.prefab");
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, "CanisterPlasma", prefab, "EditModeTest_Canister");
            so.indestructible = true;
            Assert.IsTrue(context.Map.PlaceTileObject(so, home, Direction.North, true, false, false, out GameObject go));
            _instantiated.Add(go);
            BreakableDevice casing = go.GetComponent<BreakableDevice>();
            Draggable draggable = go.GetComponent<Draggable>();
            var service = new StructuralDamageService(context.Query, context.Construction);
            SceneRegistry<Draggable>.Register(draggable);
            try
            {
                go.transform.position = standing + new Vector3(0.3f, 0f, -0.2f);
                service.TryApplyStructuralDamage(context.Query.WorldToTile(home), 100f, StructuralDamageSource.Blast);
                Assert.AreEqual(casing.MaxIntegrity, casing.Integrity, "a blast at its old tile leaves it alone");

                service.TryApplyStructuralDamage(context.Query.WorldToTile(standing), 100f, StructuralDamageSource.Blast);
                Assert.Less(casing.Integrity, casing.MaxIntegrity, "a blast where it stands hits it");
            }
            finally
            {
                SceneRegistry<Draggable>.Unregister(draggable);
            }
        }

        [TestCase(TileObjectSpecificType.Wood, true)]
        [TestCase(TileObjectSpecificType.Glass, true)]
        [TestCase(TileObjectSpecificType.Poker, false)]
        [TestCase(TileObjectSpecificType.Steel, true)]
        public void TableDamage_OnlySupportsSelectedMaterials(TileObjectSpecificType material, bool supported)
        {
            var so = ScriptableObject.CreateInstance<TileObjectSo>();
            try
            {
                so.layer = TileLayer.FurnitureBase;
                so.genericType = TileObjectGenericType.Table;
                so.specificType = material;
                Assert.AreEqual(supported, StructuralIntegrityRules.IsStructural(so));
            }
            finally { Object.DestroyImmediate(so); }
        }

        [TestCase(StructuralMaterialOverride.Derived, true)]
        [TestCase(StructuralMaterialOverride.Wood, false)]
        public void OptedInFurniture_IsStructural_AndMetalOnlyByMaterial(StructuralMaterialOverride material, bool metal)
        {
            var so = ScriptableObject.CreateInstance<TileObjectSo>();
            try
            {
                so.layer = TileLayer.FurnitureBase;
                so.structuralDamageEnabled = true;
                so.impactMaterial = material;
                Assert.IsTrue(StructuralIntegrityRules.IsStructural(so));
                Assert.AreEqual(metal, StructuralIntegrityRules.IsMetalFurniture(so));
            }
            finally { Object.DestroyImmediate(so); }
        }

        [TestCase(TileLayer.Turf, TileObjectGenericType.Wall)]
        [TestCase(TileLayer.Turf, TileObjectGenericType.Floor)]
        [TestCase(TileLayer.Plenum, TileObjectGenericType.Plenum)]
        [TestCase(TileLayer.FurnitureBase, TileObjectGenericType.Table)]
        public void Indestructible_TakesNoStructuralDamage(TileLayer layer, TileObjectGenericType type)
        {
            var so = ScriptableObject.CreateInstance<TileObjectSo>();
            try
            {
                so.layer = layer;
                so.genericType = type;
                so.specificType = TileObjectSpecificType.Steel;
                so.structuralDamageEnabled = true;
                so.indestructible = true;
                Assert.IsFalse(StructuralIntegrityRules.IsStructural(so));
                Assert.IsFalse(StructuralIntegrityRules.IsBlastFloor(so));
            }
            finally { Object.DestroyImmediate(so); }
        }

        [Test]
        public void StageFromRemaining_UsesProvisionalFractions()
        {
            const float max = 100f;
            Assert.AreEqual(StructuralIntegrityStage.Intact, StructuralIntegrityRules.StageFromRemaining(100f, max));
            Assert.AreEqual(StructuralIntegrityStage.Intact, StructuralIntegrityRules.StageFromRemaining(71f, max));
            Assert.AreEqual(StructuralIntegrityStage.Damaged, StructuralIntegrityRules.StageFromRemaining(70f, max));
            Assert.AreEqual(StructuralIntegrityStage.Damaged, StructuralIntegrityRules.StageFromRemaining(36f, max));
            Assert.AreEqual(StructuralIntegrityStage.Cracked, StructuralIntegrityRules.StageFromRemaining(35f, max));
            Assert.AreEqual(StructuralIntegrityStage.Destroyed, StructuralIntegrityRules.StageFromRemaining(0f, max));
        }

        [Test]
        public void ApplyDamage_TransitionsToDamagedThenCracked()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 wallPos = new Vector3(1, 0, 1);
            TileMapTestUtilities.PlacePlenum(context, wallPos);
            TileMapTestUtilities.PlaceAirtightWall(context, wallPos);

            var service = new StructuralDamageService(context.Query, context.Construction);
            TileCoord coord = context.Query.WorldToTile(wallPos);

            Assert.IsTrue(service.TryApplyStructuralDamage(coord, 30f, StructuralDamageSource.Console));
            Assert.IsTrue(service.TryGetIntegrity(coord, out StructuralIntegrityStage stage, out float remaining, out float max));
            Assert.AreEqual(StructuralIntegrityStage.Damaged, stage);
            Assert.AreEqual(70f, remaining, 0.01f);
            Assert.AreEqual(100f, max, 0.01f);

            Assert.IsTrue(service.TryApplyStructuralDamage(coord, 35f, StructuralDamageSource.Console));
            Assert.IsTrue(service.TryGetIntegrity(coord, out stage, out remaining, out _));
            Assert.AreEqual(StructuralIntegrityStage.Cracked, stage);
            Assert.AreEqual(35f, remaining, 0.01f);
        }

        [Test]
        public void CrackedWall_IsNotAirtight_ButStillHasWall()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 wallPos = new Vector3(2, 0, 2);
            TileMapTestUtilities.PlacePlenum(context, wallPos);
            TileMapTestUtilities.PlaceAirtightWall(context, wallPos);

            TileCoord coord = context.Query.WorldToTile(wallPos);
            Assert.IsTrue(context.Query.TryGetOccupant(coord, TileLayer.Turf, Direction.North, out ITileOccupant occupant));
            var placed = (PlacedTileObject)occupant;
            placed.ServerSetIntegrity(35f, StructuralIntegrityStage.Cracked);

            Assert.IsTrue(context.Query.TryGetOccupancy(coord, out TileOccupancy occupancy));
            Assert.IsTrue(occupancy.HasWall);
            Assert.IsFalse(occupancy.IsAirtight);
        }

        [Test]
        public void Destroyed_ClearsTurfWall()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 wallPos = new Vector3(3, 0, 3);
            TileMapTestUtilities.PlacePlenum(context, wallPos);
            TileMapTestUtilities.PlaceAirtightWall(context, wallPos);

            var service = new StructuralDamageService(context.Query, context.Construction);
            TileCoord coord = context.Query.WorldToTile(wallPos);

            Assert.IsTrue(service.TryApplyStructuralDamage(coord, 100f, StructuralDamageSource.Console));
            Assert.IsFalse(service.TryGetIntegrity(coord, out _, out _, out _));
            Assert.IsFalse(context.Query.TryGetOccupant(coord, TileLayer.Turf, Direction.North, out _));
            Assert.IsTrue(context.Query.TryGetOccupancy(coord, out TileOccupancy occupancy));
            Assert.IsFalse(occupancy.HasWall);
        }

        [Test]
        public void NonStructuralTurf_ReturnsFalse()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 floorPos = new Vector3(4, 0, 4);
            TileMapTestUtilities.PlacePlenum(context, floorPos);

            TileObjectSo floorSo = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "TestFloor");
            floorSo.genericType = TileObjectGenericType.Floor;
            Assert.IsTrue(context.Map.PlaceTileObject(
                floorSo, floorPos, Direction.North, skipBuildCheck: true, replaceExisting: false, skipAdjacency: false, out _));

            var service = new StructuralDamageService(context.Query, context.Construction);
            TileCoord coord = context.Query.WorldToTile(floorPos);
            Assert.IsFalse(service.TryApplyStructuralDamage(coord, 50f, StructuralDamageSource.Console));
        }

        [Test]
        public void Window_UsesLowerDefaultMaxIntegrity()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            Vector3 pos = new Vector3(5, 0, 5);
            TileMapTestUtilities.PlacePlenum(context, pos);
            TileMapTestUtilities.PlaceWindow(context, pos);

            var service = new StructuralDamageService(context.Query, context.Construction);
            TileCoord coord = context.Query.WorldToTile(pos);
            Assert.IsTrue(service.TryGetIntegrity(coord, out _, out float remaining, out float max));
            Assert.AreEqual(StructuralIntegrityRules.DefaultWindowMaxIntegrity, max, 0.01f);
            Assert.AreEqual(max, remaining, 0.01f);
        }
    }
}
