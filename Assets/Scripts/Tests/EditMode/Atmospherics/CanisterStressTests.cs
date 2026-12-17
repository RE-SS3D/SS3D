using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Atmospherics
{
    /// <summary>Canisters over their pressure limit and in fires (atmospherics.md §6): wear, warning, burst.</summary>
    public sealed class CanisterStressTests
    {
        private const float Room = AtmosConstants.StandardTemperature;
        private const int MaxTicks = 600;
        private const string PrefabFolder = "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Canisters/";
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

        [Test]
        public void Wear_TakesTgsEighteenSeconds_AtTheLimit_AndFasterAbove()
        {
            const float limit = CanisterStress.CanisterLimitKpa;
            Assert.AreEqual(0f, CanisterStress.WearPerSecond(limit, limit, Room), "at the limit it holds");
            Assert.AreEqual(18f, 1f / CanisterStress.WearPerSecond(limit * 1.0001f, limit, Room), 0.01f);
            Assert.AreEqual(9f, 1f / CanisterStress.WearPerSecond(limit * 2f, limit, Room), 0.01f);
            Assert.AreEqual(1.8f, 1f / CanisterStress.WearPerSecond(limit * 100f, limit, Room), 0.01f, "/tg/'s ten times is the most");
            Assert.AreEqual(0f, CanisterStress.WearPerSecond(0f, limit, CanisterStress.FireKelvin));
            Assert.AreEqual(18f, 1f / CanisterStress.WearPerSecond(0f, limit, CanisterStress.FireKelvin + 1f), 0.01f,
                "fire wears an empty canister too");
        }

        // Guards the warning before any damage (owner, 2026-12-16), and that a cold full canister never gives it.
        [Test]
        public void NearItsLimit_ItWarns_AndNothingWears()
        {
            GasCanister canister = InRoom("CanisterNitrogen", 3, out _, out AtmosSimulation air);
            using (air)
            {
                AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(air);
                BreakableDevice device = canister.GetComponent<BreakableDevice>();
                canister.ServerTick(cells, AtmosConstants.TickInterval);
                Assert.IsFalse(canister.IsNearLimit, "full and cold");

                foreach (float share in new[] { 0.79f, 0.85f, 0.99f })
                {
                    Assert.IsTrue(canister.Contents.SetPressureNow(cells, CanisterStress.CanisterLimitKpa * share, MatterAccount.Admin));
                    for (int i = 0; i < 20; i++)
                        canister.ServerTick(cells, AtmosConstants.TickInterval);

                    Assert.AreEqual(share > CanisterStress.WarningShare, canister.IsNearLimit, $"at {share:P0}");
                    Assert.IsFalse(canister.IsStraining);
                }

                Assert.AreEqual(device.MaxIntegrity, device.Integrity, "the warning costs nothing");
                Assert.IsTrue(canister.Contents.SetPressureNow(cells, CanisterStress.CanisterLimitKpa * 1.1f, MatterAccount.Admin));
                canister.ServerTick(cells, AtmosConstants.TickInterval);
                Assert.IsTrue(canister.IsStraining);
                Assert.IsFalse(canister.IsNearLimit);
            }
        }

        // Guards the prefabs' limits: a worn casing holds less, but never so little that a cold canister or tank destroys itself.
        [TestCase("CanisterNitrogen", 10000f)]
        [TestCase("LargeTankAir", 46000f)]
        public void DamageLowersTheLimit_ButAColdCanisterAlwaysHolds(string prefab, float rated)
        {
            GasCanister canister = InRoom(prefab, 3, out _, out AtmosSimulation air);
            using (air)
            {
                BreakableDevice device = canister.GetComponent<BreakableDevice>();
                Assert.AreEqual(rated, canister.ServerLimitKpa, 1f);
                device.ServerApplyDamage(device.MaxIntegrity * 0.5f, StructuralDamageSource.Blast);
                Assert.AreEqual(rated * 0.75f, canister.ServerLimitKpa, 1f, "half worn, three quarters of the limit");
                device.ServerApplyDamage(device.MaxIntegrity * 0.49f, StructuralDamageSource.Blast);
                Assert.IsFalse(canister.IsBurst);
                Assert.Greater(canister.ServerLimitKpa, canister.Contents.PressureKpa);
            }
        }

        [Test]
        public void AWornCanister_StrainsAtAPressureAWholeOneHolds()
        {
            const float hot = 560f; // about 8,700 kPa: under the whole limit, over the half-worn one
            foreach (bool worn in new[] { false, true })
            {
                GasCanister canister = InRoom("CanisterNitrogen", 3, out _, out AtmosSimulation air);
                using (air)
                {
                    AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(air);
                    BreakableDevice device = canister.GetComponent<BreakableDevice>();
                    if (worn)
                        device.ServerApplyDamage(device.MaxIntegrity * 0.5f, StructuralDamageSource.Blast);

                    Heat(canister, cells, hot);
                    canister.ServerTick(cells, AtmosConstants.TickInterval);
                    Assert.AreEqual(worn, canister.IsStraining);
                }
            }
        }

        [Test]
        public void AHotRoom_WarmsACanister_UntilItLeaksAndBursts_LosingNothing()
        {
            GasCanister canister = InRoom("CanisterNitrogen", 5, out TileCoord cell, out AtmosSimulation air);
            using (air)
            {
                AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(air);
                FillRoom(air, cell.MapId, 5, 1500f);
                Heat(canister, cells, 642f); // the last stretch is the room's: the casing insulates
                canister.ServerTick(cells, AtmosConstants.TickInterval);
                bool strained = false;
                bool leaked = false;
                int ticks = 0;
                MatterAudit.Due = true;
                Assert.IsTrue(MatterAudit.Begin("test.canister", cells.Ledger));
                // Only the canister's ticks, with the room held still: the simulation's own books are AtmosTickAuditTests'.
                while (!canister.IsBurst && ticks++ < MaxTicks)
                {
                    cells.SetKelvinNow(cell, 1200f, MatterAccount.Admin);
                    canister.ServerTick(cells, AtmosConstants.TickInterval);
                    strained |= canister.IsStraining;
                    leaked |= canister.LeakFlow > 0f;
                }

                canister.ServerTick(cells, AtmosConstants.TickInterval);
                int leaks = MatterAudit.End();
                MatterAudit.Due = false;
                Assert.IsTrue(canister.IsBurst, $"it bursts within {MaxTicks} ticks (now {canister.Contents.PressureKpa:F0} kPa)");
                Assert.IsTrue(strained, "over its limit first");
                Assert.IsTrue(leaked, "a worn casing leaks before it bursts");
                Assert.IsFalse(canister.IsStraining);
                Assert.Zero(leaks, "every mole and joule is accounted for");
                Assert.AreEqual(0f, canister.Contents.TotalMoles, 0.01f);
            }
        }

        // Guards the insulation (owner, 2026-12-16): a hot canister once heated its room past the air alarm's 50 °C in seconds.
        [Test]
        public void AHotCanister_LeavesTheRoomCool()
        {
            GasCanister canister = InRoom("CanisterNitrogen", 7, out TileCoord cell, out AtmosSimulation air);
            using (air)
            {
                AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(air);
                Heat(canister, cells, 573.15f);
                for (int tick = 0; tick * AtmosConstants.TickInterval < 60f; tick++)
                {
                    air.Tick(AtmosConstants.TickInterval);
                    canister.ServerTick(cells, AtmosConstants.TickInterval);
                }

                Assert.IsTrue(air.TryGetCellTemperature(cell, out float kelvin));
                Assert.Less(kelvin, AirAlarmConstants.HighTemperatureKelvin, "its own tile, the hottest");
                Assert.Greater(kelvin, Room, "it does warm the room");
            }
        }

        [Test]
        public void Cooling_StopsTheStrain_ButTheWearStays()
        {
            GasCanister canister = InRoom("CanisterNitrogen", 3, out _, out AtmosSimulation air);
            using (air)
            {
                AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(air);
                BreakableDevice device = canister.GetComponent<BreakableDevice>();
                Heat(canister, cells, 700f);
                for (int i = 0; i < 5; i++)
                    canister.ServerTick(cells, AtmosConstants.TickInterval);

                float worn = device.Integrity;
                Assert.IsTrue(canister.IsStraining);
                Assert.Less(worn, device.MaxIntegrity);
                Assert.AreEqual(0, canister.Holes.Count, "strain wears the casing without a hole");

                Heat(canister, cells, AtmosConstants.StandardTemperature);
                for (int i = 0; i < 20; i++)
                    canister.ServerTick(cells, AtmosConstants.TickInterval);

                Assert.IsFalse(canister.IsStraining);
                Assert.AreEqual(worn, device.Integrity, "no repair");
            }
        }

        [Test]
        public void APlasmaFire_BurstsACanister_AfterTimeToReact()
        {
            GasCanister canister = InRoom("CanisterNitrogen", 5, out TileCoord cell, out AtmosSimulation air);
            using (air)
            {
                AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(air);
                for (int x = 1; x <= 5; x++)
                    for (int z = 1; z <= 5; z++)
                        air.DebugAddMoles(new TileCoord(cell.MapId, x, z), AtmosConstants.Plasma, 60f);

                FillRoom(air, cell.MapId, 5, 1000f);
                int ticks = 0;
                while (!canister.IsBurst && ticks++ < MaxTicks)
                {
                    air.Tick(AtmosConstants.TickInterval);
                    canister.ServerTick(cells, AtmosConstants.TickInterval);
                }

                float seconds = ticks * AtmosConstants.TickInterval;
                Assert.That(seconds, Is.InRange(10f, 25f), "warned by the creaks, then gone");
            }
        }

        [Test]
        public void OnAPort_TheLineSetsItsHeat_SoItTradesNoneWithTheRoom()
        {
            GasCanister canister = InRoom("CanisterNitrogen", 3, out TileCoord cell, out AtmosSimulation air);
            using (air)
            {
                AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(air);
                FillRoom(air, cell.MapId, 3, 1000f);
                var port = new GameObject("Port").AddComponent<AtmosConnectorPort>();
                _instantiated.Add(port.gameObject);
                Assert.IsTrue(port.ServerAttach(canister.Contents));
                canister.ServerTick(cells, AtmosConstants.TickInterval);
                Assert.AreEqual(AtmosConstants.StandardTemperature, canister.Contents.Temperature, 0.001f);

                port.ServerDetach(canister.Contents);
                canister.ServerTick(cells, AtmosConstants.TickInterval);
                Assert.Greater(canister.Contents.Temperature, AtmosConstants.StandardTemperature);
            }
        }

        [Test]
        public void SettingItsPressure_KeepsMixAndHeat_AndAnEmptyOneRefuses()
        {
            GasCanister canister = InRoom("CanisterAir", 3, out _, out AtmosSimulation air);
            using (air)
            {
                AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(air);
                CanisterContents contents = canister.Contents;
                float oxygen = contents.Moles[AtmosConstants.Oxygen.Value] / contents.TotalMoles;
                foreach (float kpa in new[] { 12000f, 800f })
                {
                    Assert.IsTrue(contents.SetPressureNow(cells, kpa, MatterAccount.Admin));
                    Assert.AreEqual(kpa, contents.PressureKpa, kpa * 0.001f);
                    Assert.AreEqual(Room, contents.Temperature, 0.1f);
                    Assert.AreEqual(oxygen, contents.Moles[AtmosConstants.Oxygen.Value] / contents.TotalMoles, 0.001f);
                }

                var empty = new CanisterContents(2f);
                Assert.IsFalse(empty.SetPressureNow(cells, 500f, MatterAccount.Admin));
                Assert.IsFalse(empty.SetKelvinNow(cells, 500f, MatterAccount.Admin));
                empty.Leave();
            }
        }

        [Test]
        public void Creaks_QuickenAsTheCasingWears() =>
            Assert.Less(CanisterStress.CreakSeconds(0.2f), CanisterStress.CreakSeconds(0.9f));

        private static void Heat(GasCanister canister, AtmosLedgerSite cells, float kelvin) =>
            Assert.IsTrue(canister.Contents.SetKelvinNow(cells, kelvin, MatterAccount.Admin));

        private static void FillRoom(AtmosSimulation air, int mapId, int size, float kelvin)
        {
            for (int x = 1; x <= size; x++)
                for (int z = 1; z <= size; z++)
                    air.SetTemperature(new TileCoord(mapId, x, z), kelvin);
        }

        private GasCanister InRoom(string prefabName, int size, out TileCoord cell, out AtmosSimulation air)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            air = AtmosTestFixtures.CreateSealedRoomSimulation(context, size, out int mapId);
            cell = AtmosTestFixtures.InteriorCoord(mapId, size);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + prefabName + ".prefab");
            GameObject go = Object.Instantiate(prefab, new Vector3(cell.Grid.x, 0f, cell.Grid.y), Quaternion.identity);
            _instantiated.Add(go);
            SetField(go.GetComponent<PlacedTileObject>(), "_mapId", mapId);
            GasCanister canister = go.GetComponent<GasCanister>();
            canister.ServerInitialize();
            go.GetComponent<CanisterDamageLink>().Bind();
            return canister;
        }

        private static void SetField(object target, string name, object value) =>
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
    }
}
