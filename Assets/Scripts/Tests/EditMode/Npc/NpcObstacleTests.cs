using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Navigation;
using SS3D.Systems.Npc;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace EditorTests.Npc
{
    /// <summary>What a carp bites through and how many bites each takes (npcs.md §5), against the real tile assets.</summary>
    public class NpcObstacleTests
    {
        private const string Walls = "Assets/Content/Data/TileMap/Resources/Structures/Walls/";
        private const string Doors = "Assets/Content/Data/TileMap/Resources/Structures/Doors/";

        private static readonly Vector3 Cell = new(3, 0, 3);

        private readonly List<GameObject> _objects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _objects)
            {
                if (go != null)
                {
                    Object.DestroyImmediate(go);
                }
            }

            _objects.Clear();
        }

        [TestCase(Doors + "AirlockExternal.asset", NpcObstacles.DoorBites)]
        [TestCase(Doors + "FirelockVariants/Firelock.asset", NpcObstacles.FirelockBites)]
        [TestCase(Doors + "FirelockVariants/FirelockGlass.asset", NpcObstacles.FirelockBites)]
        [TestCase(Walls + "DualGridSteelWindow.asset", NpcObstacles.WindowBites)]
        [TestCase(Walls + "DualGridSteelWindowReinforced.asset", NpcObstacles.ReinforcedWindowBites)]
        [TestCase(Walls + "DualGridSteelWindowFrame.asset", 0)]
        [TestCase(Walls + "DualGridSteelWall.asset", 0)]
        [TestCase(Walls + "DualGridSteelWallReinforced.asset", 0)]
        public void BitesToBreak_FollowTg(string path, int bites)
        {
            TileObjectSo so = AssetDatabase.LoadAssetAtPath<TileObjectSo>(path);
            Assert.IsNotNull(so, path);
            Assert.AreEqual(bites, NpcObstacles.BitesToBreak(so));
        }

        [Test]
        public void TheLastBiteBreaksIt_AndNotOneBefore()
        {
            float max = StructuralIntegrityRules.DefaultDoorMaxIntegrity;
            float bite = NpcObstacles.ForcePerBite(max, NpcObstacles.DoorBites);
            Assert.Less(bite * (NpcObstacles.DoorBites - 1), max);
            Assert.GreaterOrEqual(bite * NpcObstacles.DoorBites, max);
        }

        [Test]
        public void ACreatureBiteIsNotResisted()
        {
            StructuralResistance steel = StructuralIntegrityRules.ResolveResistance(
                AssetDatabase.LoadAssetAtPath<TileObjectSo>(Doors + "AirlockExternal.asset"));
            Assert.AreEqual(10f, StructuralIntegrityRules.ResolveLandedForce(steel, 10f, StructuralDamageSource.Creature,
                StructuralDamageKind.Slash));
        }

        /// <summary>
        /// A shut firelock alone in a doorway is in the carp's way like a door, and its bite is sized for the firelock it
        /// lands on, not an airlock that isn't there; in front of an airlock, the firelock still takes the bite first.
        /// </summary>
        [TestCase(false)]
        [TestCase(true)]
        public void AShutFirelock_IsBittenAsAFirelock_WithOrWithoutAnAirlock(bool withAirlock)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, Cell);
            if (withAirlock)
            {
                TileObjectSo airlock = ShutterTile(TileLayer.Turf, "TestBiteAirlock", open: false);
                airlock.genericType = TileObjectGenericType.Door;
                Assert.IsTrue(context.Construction.TryPlaceTile(airlock, Cell, Direction.North, false).Success);
            }

            TileObjectSo firelock = ShutterTile(TileLayer.Firelock, "TestBiteFirelock", open: false);
            Assert.IsTrue(context.Construction.TryPlaceTile(firelock, Cell, Direction.North, false).Success);

            TileCoord coord = context.Query.WorldToTile(Cell, context.Map.MapId);
            Assert.IsTrue(context.Query.TryGetOccupancy(coord, out TileOccupancy occupancy));
            Assert.IsTrue(NavWalkability.IsBreakable(true, occupancy), "the path may go through it");

            Assert.IsTrue(NpcObstacles.TryGetBiteTarget(context.Query, coord, out StructuralHitTarget target, out int bites));
            Assert.AreEqual(TileLayer.Firelock, target.Placed.tileObjectSO.layer);
            Assert.AreEqual(NpcObstacles.FirelockBites, bites);
        }

        private TileObjectSo ShutterTile(TileLayer layer, string name, bool open)
        {
            GameObject prefab = new(name);
            prefab.AddComponent<PlacedTileObject>();
            prefab.AddComponent<TestShutter>().Open = open;
            _objects.Add(prefab);
            return TileMapTestUtilities.CreateTileSo(layer, name, prefab, "npc-obstacle-" + name);
        }

        private sealed class TestShutter : MonoBehaviour, IDynamicTileOccupant
        {
            public bool Open;

            public bool IsOpen => Open;
        }
    }
}
