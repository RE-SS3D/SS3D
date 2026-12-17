using EditorTests.Atmospherics;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Substances;
using SS3D.Systems.Supermatter;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Supermatter
{
    /// <summary>
    /// The crystal on a tile: it steps on atmos time, takes in and gives back its tile's gas, publishes what
    /// clients see, and counts down (supermatter-engine.plan.md sm-crystal).
    /// </summary>
    public class SupermatterCrystalTests
    {
        private List<GameObject> _instantiated;
        private AtmosSimulation _turf;
        private AtmosLedgerSite _cells;

        [SetUp]
        public void SetUp() => _instantiated = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            MatterAudit.End();
            MatterAudit.Due = false;
            _turf?.Dispose();
            _turf = null;
            foreach (GameObject go in _instantiated)
                Object.DestroyImmediate(go);
            _instantiated.Clear();
        }

        [Test]
        public void Crystal_StepsEveryHalfSecondOfAtmosTime_AndPublishesItsState()
        {
            SupermatterCrystal crystal = Spawn();
            crystal.Model.InternalEnergy = 1000f;

            // 0.2 s atmos ticks: steps land at 0.6 s and 1.0 s.
            for (int i = 0; i < 5; i++)
                crystal.ServerTick(_cells, AtmosConstants.TickInterval);

            float afterOne = 1000f - SupermatterModel.PowerDecay(1000f);
            Assert.AreEqual(afterOne - SupermatterModel.PowerDecay(afterOne), crystal.Model.InternalEnergy, 0.01f);
            Assert.AreEqual(SupermatterStatus.Normal, crystal.Status);
            Assert.AreEqual(750f, crystal.ApproximatePower);
            Assert.AreEqual(100f, crystal.IntegrityPercent);
        }

        [Test]
        public void Crystal_GivesBackTheGasItTook_PlusWaste()
        {
            SupermatterCrystal crystal = Spawn();
            crystal.Model.InternalEnergy = 1500f;
            float nitrogenBefore = _turf.GetMoles(crystal.Coord, AtmosConstants.Nitrogen);
            _turf.TryGetCellTemperature(crystal.Coord, out float temperatureBefore);

            crystal.ServerTick(_cells, SupermatterConstants.StepSeconds);

            Assert.AreEqual(nitrogenBefore, _turf.GetMoles(crystal.Coord, AtmosConstants.Nitrogen), 1e-3f);
            Assert.Greater(_turf.GetMoles(crystal.Coord, AtmosConstants.Plasma), 0f);
            _turf.TryGetCellTemperature(crystal.Coord, out float temperatureAfter);
            Assert.Greater(temperatureAfter, temperatureBefore);
            Assert.AreEqual(0.15f * nitrogenBefore, crystal.Model.Gas.MolesOf(AtmosConstants.Nitrogen.Value), 0.01f);
        }

        [Test]
        public void Crystal_BooksItsWasteAndHeat_ToTheSupermatterAccount()
        {
            SupermatterCrystal crystal = Spawn();
            crystal.Model.InternalEnergy = 1500f;
            ushort plasma = _cells.ReagentOf(AtmosConstants.Plasma.Value);
            float joulesBefore = _cells.HeatCapacity(crystal.Coord) * AtmosConstants.StandardTemperature;

            MatterAudit.Due = true;
            Assert.IsTrue(MatterAudit.Begin("test.supermatter", _cells.Ledger));
            crystal.ServerTick(_cells, SupermatterConstants.StepSeconds);
            Assert.Zero(MatterAudit.End(), "nothing appears beside the ledger");

            float given = _turf.GetMoles(crystal.Coord, AtmosConstants.Plasma);
            Assert.AreEqual(-given, (float)_cells.Ledger.AccountMoles(MatterAccount.Supermatter, plasma), 1e-5f);
            _turf.TryGetCellTemperature(crystal.Coord, out float after);
            float gained = _cells.HeatCapacity(crystal.Coord) * after - joulesBefore;
            Assert.AreEqual(gained, (float)-_cells.Ledger.AccountJoules(MatterAccount.Supermatter), 1e-3f * joulesBefore);
        }

        [Test]
        public void Crystal_PastTheExplosionPoint_CountsDownFifteenSeconds_ThenDelaminates()
        {
            SupermatterCrystal crystal = Spawn();
            crystal.Model.Damage = 200f;
            int delaminations = 0;
            crystal.Delaminated += _ => delaminations++;

            crystal.ServerTick(_cells, SupermatterConstants.StepSeconds);
            Assert.AreEqual(SupermatterStatus.Delaminating, crystal.Status);
            Assert.Greater(crystal.CountdownDeadline, 0d);

            for (int i = 0; i < 29; i++)
                crystal.ServerTick(_cells, SupermatterConstants.StepSeconds);
            Assert.AreEqual(0, delaminations, "not before 15 s");

            crystal.ServerTick(_cells, SupermatterConstants.StepSeconds);
            Assert.AreEqual(1, delaminations);

            crystal.ServerTick(_cells, SupermatterConstants.StepSeconds);
            Assert.AreEqual(1, delaminations, "it stops once delaminated");
        }

        [Test]
        public void Countdown_AbortsWhenDamageFallsBack()
        {
            var model = new SupermatterModel { Damage = 101f };
            var countdown = new SupermatterCountdown();
            Assert.IsTrue(countdown.AfterStep(model));
            Assert.IsTrue(countdown.Running);
            Assert.AreEqual(SupermatterStatus.Delaminating, model.Status);

            model.Damage = 99f;
            Assert.IsTrue(countdown.AfterStep(model));
            Assert.IsFalse(countdown.Running);
            Assert.AreNotEqual(SupermatterStatus.Delaminating, model.Status);
        }

        [Test]
        public void Spaced_WhenItsTileOrANeighbourHasNoFloor()
        {
            SupermatterCrystal crystal = Spawn();
            Assert.IsFalse(SupermatterTurfExchange.IsSpaced(_turf, crystal.Coord));

            // The room's corner sits beside a wall, and beyond the wall is space: walls don't count.
            Assert.IsFalse(SupermatterTurfExchange.IsSpaced(_turf, new TileCoord(crystal.Coord.MapId, 1, 1)));
            Assert.IsTrue(SupermatterTurfExchange.IsSpaced(_turf, new TileCoord(crystal.Coord.MapId, 10, 10)));
        }

        [Test]
        public void Visuals_FollowTgsLightAndHumFormulas()
        {
            Assert.AreEqual(4f, SupermatterVisuals.LightRange(0f));
            Assert.AreEqual(7f, SupermatterVisuals.LightRange(3200f));
            Assert.AreEqual(10f, SupermatterVisuals.LightRange(9000f));
            Assert.AreEqual(2f, SupermatterVisuals.LightPower(1500f));
            Assert.AreEqual(0.8f, SupermatterVisuals.HumVolume(1500f), 1e-5f);
            Assert.AreEqual(1f, SupermatterVisuals.HumVolume(5000f), 1e-5f);
            Assert.IsFalse(SupermatterVisuals.Delamming(70f), "tg damage 270 of 900 still hums calm");
            Assert.IsTrue(SupermatterVisuals.Delamming(66f), "tg damage 306 of 900 hums delamming");
            Assert.AreEqual(6, SupermatterVisuals.PowerBand(1500f));
        }

        private SupermatterCrystal Spawn()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            _turf = AtmosTestFixtures.CreateSealedRoomSimulation(context, 3, out int mapId);
            _cells = AtmosTestFixtures.Ledgered(_turf);
            TileCoord centre = AtmosTestFixtures.InteriorCoord(mapId, 3);
            float[] nitrogen = new float[AtmosConstants.DefaultGasCount];
            nitrogen[AtmosConstants.Nitrogen.Value] = 200f;
            for (int x = 1; x <= 3; x++)
            {
                for (int z = 1; z <= 3; z++)
                    _turf.HoldCell(new TileCoord(mapId, x, z), nitrogen, AtmosConstants.StandardTemperature);
            }

            var go = new GameObject("Supermatter");
            _instantiated.Add(go);
            go.transform.position = new Vector3(centre.Grid.x, 0f, centre.Grid.y);
            SupermatterCrystal crystal = go.AddComponent<SupermatterCrystal>();
            FieldInfo mapField = typeof(PlacedTileObject).GetField("_mapId", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(mapField);
            mapField.SetValue(go.GetComponent<PlacedTileObject>(), mapId);
            Assert.AreEqual(centre, crystal.Coord);
            return crystal;
        }
    }
}
