using NUnit.Framework;
using SS3D.Systems.Npc;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEditor;

namespace EditorTests.Npc
{
    /// <summary>What a carp bites through and how many bites each takes (npcs.md §5), against the real tile assets.</summary>
    public class NpcObstacleTests
    {
        private const string Walls = "Assets/Content/Data/TileMap/Resources/Structures/Walls/";
        private const string Doors = "Assets/Content/Data/TileMap/Resources/Structures/Doors/";

        [TestCase(Doors + "AirlockExternal.asset", NpcObstacles.DoorBites)]
        [TestCase(Walls + "DualGridSteelWindow.asset", NpcObstacles.WindowBites)]
        [TestCase(Walls + "DualGridSteelWindowReinforced.asset", NpcObstacles.ReinforcedWindowBites)]
        [TestCase(Walls + "DualGridSteelWindowFrame.asset", NpcObstacles.FrameBites)]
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
    }
}
