using NUnit.Framework;
using SS3D.Data.Persistence;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.Commands;
using SS3D.Systems.Tile.TileMapCreator;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>Holding an item on a locker in the map editor: how the wheel counts, and what the edit carries and costs.</summary>
    public sealed class MapEditorLockerFillTests
    {
        [TestCase(1, 1f, false, 2)]
        [TestCase(5, -2f, false, 3)]
        [TestCase(1, -3f, false, 1, Description = "never below one")]
        [TestCase(15, 4f, false, 16, Description = "never past the room")]
        [TestCase(3, 1f, true, 13)]
        [TestCase(14, -1f, true, 4)]
        public void TheWheel_ChangesTheAmount_WithinTheRoom(int amount, float wheel, bool fast, int expected)
        {
            Assert.AreEqual(expected, ConstructionLockerFill.Scrolled(amount, 16, ref wheel, fast));
            Assert.AreEqual(0f, wheel, "the notches are spent");
        }

        [Test]
        public void ASmoothWheel_AddsUpToWholeItems()
        {
            float wheel = 0f;
            int amount = 1;
            for (int i = 0; i < 8; i++)
            {
                wheel += 0.25f;
                amount = ConstructionLockerFill.Scrolled(amount, 16, ref wheel, fast: false);
            }

            Assert.AreEqual(3, amount);
        }

        [Test]
        public void AStore_CostsOnePerItem_WithWhatEachCarries()
        {
            MapEditorCommandDto store = Store("Medkit", 12);
            Assert.AreEqual(12, MapEditorSandboxRules.OperationCost(store));

            store.Amount = int.MaxValue;
            Assert.AreEqual(StoreItemsCommand.MaxAmount, MapEditorSandboxRules.OperationCost(store));

            store.Amount = -4;
            Assert.AreEqual(1, MapEditorSandboxRules.OperationCost(store));
        }

        [Test]
        public void ASandboxBuilder_CannotStoreTheDisk()
        {
            Assert.IsTrue(MapEditorSandboxRules.IsDenied(Store("NuclearAuthenticationDisk", 1)));
            Assert.IsFalse(MapEditorSandboxRules.IsDenied(Store("Medkit", 1)));
        }

        [Test]
        public void ADropperCopy_IsStoredWithItsSetup()
        {
            SavedSetupEntry[] setup = { new("container", "{}") };
            MapEditorSetupCopy copy = new();
            copy.Hold("Backpack", setup);
            MapEditorCommandDto[] commands = { Store("Backpack", 2), Store("Medkit", 2) };
            copy.ApplyTo(commands);

            Assert.AreSame(setup, commands[0].Setup);
            Assert.IsNull(commands[1].Setup);
        }

        [Test]
        public void TheCommand_SurvivesTheTripToTheServer()
        {
            MapEditorCommandDto sent = Store("Medkit", 7);
            MapEditorCommandDto back = MapEditorCommandFactory.FromDto(sent, null).ToDto();

            Assert.AreEqual(MapEditorCommandKind.StoreItems, back.Kind);
            Assert.AreEqual(("Medkit", "Locker", 7), (back.AssetName, back.SecondaryAssetName, back.Amount));
            Assert.AreEqual(sent.Position, back.Position);
        }

        private static MapEditorCommandDto Store(string item, int amount) => new()
        {
            Kind = MapEditorCommandKind.StoreItems,
            AssetName = item,
            SecondaryAssetName = "Locker",
            Position = new Vector3(3f, 0f, 4f),
            Amount = amount,
        };
    }
}
