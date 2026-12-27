using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Firefighting;
using SS3D.Systems.Health;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using SS3D.Tests.EditMode;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Atmospherics
{
    /// <summary>design/atmospherics.md §6, Punctures push: which way, how hard, and that the push and the leak fade with the pressure.</summary>
    public sealed class PunctureThrustTests
    {
        private const string Canisters = "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics/Canisters/";
        private const string OxygenTank = "Assets/Content/WorldObjects/Items/Functional/Generic/Tanks/OxygenTank.prefab";
        private const string Extinguisher = "Assets/Content/WorldObjects/Items/Functional/Tools/Generic/FireExtinguisher.prefab";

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
        public void Acceleration_FadesWithPressure_AndHeavierGoesSlower()
        {
            float last = float.PositiveInfinity;
            foreach (float kpa in new[] { 2000f, 900f, 500f, 200f, 50f })
            {
                float now = PunctureThrust.Acceleration(kpa, 1, 5f);
                Assert.Less(now, last, $"weaker at {kpa} kPa");
                Assert.Greater(now, 0f);
                last = now;
            }

            Assert.AreEqual(0f, PunctureThrust.Acceleration(0f, 1, 5f), "no pressure, no push");
            Assert.AreEqual(0f, PunctureThrust.Acceleration(500f, 0, 5f), "no hole, no push");
            Assert.Less(PunctureThrust.Acceleration(500f, 1, 6f), PunctureThrust.Acceleration(500f, 1, 1f));
            Assert.Less(PunctureThrust.Acceleration(1e6f, 4, 0.1f), PunctureThrust.AccelerationLimit + 0.01f);
        }

        [Test]
        public void Flight_PushesAwayFromTheHole_AndTurnsOnlyOffCentre()
        {
            Transform vessel = Vessel();
            Vector3 centre = new(0f, 0.3f, 0f);
            PunctureThrust.Flight(Holes((new Vector3(0.1f, 0.3f, 0f), Vector3.right)), vessel, centre, 500f, 5f, out Vector3 push, out Vector3 turn);
            Assert.Less(push.x, -1f);
            Assert.AreEqual(0f, turn.magnitude, 1e-4f, "a jet through the centre of mass doesn't turn it");

            PunctureThrust.Flight(Holes((new Vector3(0.1f, 0.3f, 0.08f), Vector3.right)), vessel, centre, 500f, 5f, out push, out Vector3 near);
            PunctureThrust.Flight(Holes((new Vector3(0.1f, 0.3f, 0.16f), Vector3.right)), vessel, centre, 500f, 5f, out _, out Vector3 far);
            Assert.Greater(Mathf.Abs(near.y), 0.1f, "off to one side it swirls");
            Assert.AreEqual(Mathf.Abs(near.y) * 2f, Mathf.Abs(far.y), 1e-3f, "further off, faster");

            PunctureThrust.Flight(Holes((Vector3.right, Vector3.right), (Vector3.left, Vector3.left)), vessel, Vector3.zero, 500f, 5f, out push, out _);
            Assert.AreEqual(0f, push.magnitude, 1e-4f, "holes on opposite sides cancel");
        }

        [Test]
        public void Limit_KeepsItUnderTheWallTops_AndStopsSpeedingItUp()
        {
            Vector3 up = Vector3.up * 30f;
            Assert.Greater(PunctureThrust.Limit(up, Vector3.up * 0.3f, Vector3.zero, true).y, 0f);
            Assert.AreEqual(0f, PunctureThrust.Limit(up, Vector3.up * 1.5f, Vector3.up * 6f, true).y, "it would clear the walls");
            Vector3 bounced = PunctureThrust.UnderWallTops(Vector3.up * 1.5f, new Vector3(4f, 8f, 0f));
            Assert.AreEqual(4f, bounced.x);
            Assert.Less(1.5f + (bounced.y * bounced.y / (2f * -Physics.gravity.y)), StationBounds.LowWallTop, "nor does a bounce take it over them");
            Assert.AreEqual(0f, PunctureThrust.Limit(up, Vector3.zero, Vector3.zero, false).y, "in space it stays on the deck's plane");
            Assert.AreEqual(0f, PunctureThrust.Limit(Vector3.right * 20f, Vector3.zero, Vector3.right * PunctureThrust.MaxFlightSpeed, true).magnitude, 1e-4f);
            Assert.Greater(PunctureThrust.Limit(Vector3.down * 20f, Vector3.zero, Vector3.zero, true).y, -Physics.gravity.y, "hole up, it kicks off the deck");
        }

        [Test]
        public void StalledJet_KicksOffTheWall_OnlyWhileStrong()
        {
            Vector3 push = new(-20f, 16f, 0f);
            Assert.IsTrue(PunctureThrust.IsStalled(push, Vector3.zero));
            Assert.IsFalse(PunctureThrust.IsStalled(push, Vector3.left * 2f), "it is flying");
            Assert.IsFalse(PunctureThrust.IsStalled(Vector3.left * 5f, Vector3.zero), "nearly empty, it comes to rest");
            PunctureThrust.Kick(push, out Vector3 back, out Vector3 spin);
            Assert.Greater(back.x, 1f, "away from what stops it");
            Assert.Greater(spin.magnitude, 1f);
        }

        [Test]
        public void Tip_TurnsAJetOffTheDeck_AndLeavesAClimbingOne()
        {
            Vector3 down = Vector3.down * 20f;
            Vector3 tip = PunctureThrust.Tip(down, Vector3.right);
            Assert.Greater(tip.magnitude, 1f, "hole up, it doesn't stay pinned");
            Vector3 after = Quaternion.AngleAxis(20f, tip) * down;
            Assert.Greater(after.x, 0f, "it tips toward its way along the deck");
            Assert.Greater(after.y, down.y);
            Assert.Greater(PunctureThrust.Tip(down, Vector3.up).magnitude, 1f, "even with no way to choose");
            Assert.AreEqual(Vector3.zero, PunctureThrust.Tip(new Vector3(10f, 8f, 0f), Vector3.right));
            Assert.AreEqual(Vector3.zero, PunctureThrust.Tip(Vector3.zero, Vector3.right));

            Assert.AreEqual(1f, PunctureThrust.TipShare(down, Vector3.zero), "a centred hole's jet is tipped");
            float lever = PunctureThrust.FreeSpinLever * PunctureThrust.SpinPerLever * down.magnitude;
            Assert.AreEqual(0f, PunctureThrust.TipShare(down, Vector3.up * (lever * 2f)), "an offset one keeps spinning");
        }

        [Test]
        public void SlideVelocity_FadesToRestWithGasStillInside()
        {
            Transform vessel = Vessel();
            List<CanisterHole> side = Holes((Vector3.right * 0.3f, Vector3.right));
            const float full = (45f - 1f) * CanisterRelease.AtmosphereKpa;
            Vector3 fast = PunctureThrust.SlideVelocity(side, vessel, full);
            Vector3 slow = PunctureThrust.SlideVelocity(side, vessel, full * 0.5f);
            Assert.Less(fast.x, slow.x);
            Assert.Less(slow.x, 0f, "away from the hole");
            Assert.AreEqual(Vector3.zero, PunctureThrust.SlideVelocity(side, vessel, 5f * CanisterRelease.AtmosphereKpa), "its grip holds it");
            Assert.AreEqual(Vector3.zero, PunctureThrust.SlideVelocity(Holes((Vector3.up, Vector3.up)), vessel, full), "a hole on top");
        }

        [Test]
        public void Extinguisher_LosesWaterAndPressureTogether()
        {
            Assert.Greater(ExtinguisherLeakRules.Rate(100, 1), ExtinguisherLeakRules.Rate(50, 1));
            Assert.Greater(ExtinguisherLeakRules.GaugeKpa(100), ExtinguisherLeakRules.GaugeKpa(50));
            Assert.AreEqual(0f, ExtinguisherLeakRules.Rate(0, 1));
            Assert.AreEqual(0f, ExtinguisherLeakRules.Rate(100, 0));
            Assert.AreEqual(0f, ExtinguisherLeakRules.GaugeKpa(0));

            float seconds = 0f;
            float water = 100f;
            for (; water > 0f && seconds < 60f; seconds += AtmosConstants.TickInterval)
                water -= ExtinguisherLeakRules.Rate(Mathf.CeilToInt(water), 1) * AtmosConstants.TickInterval;
            Assert.That(seconds, Is.InRange(5f, 10f), "it empties about as fast as a gas tank");

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Extinguisher);
            Assert.IsNotNull(prefab.GetComponent<ExtinguisherLeak>());
            Assert.IsNotNull(prefab.GetComponent<BreakableDevice>());
            Assert.IsNotNull(prefab.GetComponent<ExtinguisherDamageLink>());
            Assert.IsNotNull(prefab.GetComponent<CanisterLeakVfx>());
        }

        [TestCase("CanisterAir", true)]
        [TestCase("CanisterPlasma", true)]
        [TestCase("LargeTankAir", false)]
        [TestCase("LargeTankPlasma", false)]
        public void OnlyPortableCanistersCanSlide(string prefab, bool slides) => Assert.AreEqual(slides,
            AssetDatabase.LoadAssetAtPath<GameObject>(Canisters + prefab + ".prefab").GetComponent<Draggable>() != null);

        [Test]
        public void HoledCanister_LeaksAndSlidesLess_AsItEmpties()
        {
            GasCanister canister = Spawn(Canisters + "CanisterNitrogen.prefab").GetComponent<GasCanister>();
            canister.ServerInitialize();
            using AtmosSimulation air = Room(out TileCoord cell);
            AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(air);
            Vector3 slide = Vector3.zero;
            canister.OnServerJet += velocity => slide = velocity;
            canister.ServerPuncture(canister.transform.position + new Vector3(0.3f, 0.5f, 0f), Vector3.right);

            float before = canister.Contents.TotalMoles;
            float room = air.GetMoles(cell, AtmosConstants.Nitrogen);
            canister.ServerTick(cells, AtmosConstants.TickInterval);
            float firstFlow = before - canister.Contents.TotalMoles;
            float firstJet = canister.LeakFlow;
            Vector3 firstSlide = slide;
            Assert.Greater(firstFlow, 0f);
            Assert.AreEqual(firstFlow, air.GetMoles(cell, AtmosConstants.Nitrogen) - room, 0.05f, "what leaves it is in the room");
            Assert.Less(firstSlide.x, 0f);

            canister.Contents.SetPressureNow(cells, 2000f, SS3D.Systems.Substances.MatterAccount.Admin);
            before = canister.Contents.TotalMoles;
            canister.ServerTick(cells, AtmosConstants.TickInterval);
            Assert.Less(before - canister.Contents.TotalMoles, firstFlow);
            Assert.Less(canister.LeakFlow, firstJet, "a weaker spray");
            Assert.Less(slide.magnitude, firstSlide.magnitude, "a weaker push");
        }

        [Test]
        public void Brake_EndsTheStepShortOfTheWall_AndKeepsTheSpeedAlongIt()
        {
            const float seconds = 0.02f;
            Vector3 fast = new(-16f, 0f, 3f);
            float step = fast.magnitude * seconds;
            Vector3 braked = fast + PunctureThrust.Brake(fast, fast, Vector3.right, 0.1f, step);
            Assert.AreEqual(3f, braked.z, 1e-4f);
            Assert.That(-braked.x * seconds, Is.InRange(0.05f, 0.1f));
            Assert.Less(PunctureThrust.Brake(braked, fast, Vector3.right, 0.1f, step).magnitude, 1e-4f, "a second collider in the same wall takes nothing more");
            Assert.AreEqual(Vector3.zero, PunctureThrust.Brake(fast, fast, Vector3.left, 0.1f, step), "flying off a surface isn't braked");
        }

        // The floor tile and the plenum just under it, whole and across a seam; two wall tiles side by side.
        [TestCase(0f, -4f, 0.03f, 0f, TestName = "Landing_StopsAtTheFloor")]
        [TestCase(0f, -4f, 0.03f, 0.5f, TestName = "Landing_StopsAtAFloorSeam")]
        [TestCase(-16f, 0f, 0.1f, 0.5f, TestName = "Flight_StopsAtAWallSeam")]
        public void HoledVessel_AheadOfSeveralColliders_StopsWithoutTurningBack(float x, float y, float gap, float seam)
        {
            Vector3 origin = new(300f, 300f, 300f);
            Vector3 way = new Vector3(x, y, 0f).normalized;
            Vector3 along = Vector3.forward;
            foreach (float below in new[] { 0f, 0.014f })
            {
                foreach (float side in new[] { -0.5f, 0.5f })
                {
                    Transform box = Vessel();
                    box.gameObject.AddComponent<BoxCollider>();
                    box.position = origin + (way * (0.05f + gap + 0.5f + below)) + (along * (side - 0.5f + seam));
                }
            }

            Transform vessel = Vessel();
            vessel.position = origin;
            vessel.gameObject.AddComponent<BoxCollider>().size = Vector3.one * 0.1f;
            Rigidbody body = vessel.gameObject.AddComponent<Rigidbody>();
            body.linearVelocity = new Vector3(x, y, 0f);
            Physics.SyncTransforms();
            // High above the station it may not climb, so its jet only adds what gravity does.
            var jets = new PunctureJets();
            jets.Add(new Jet(body, Holes((Vector3.zero, Vector3.up))));
            jets.ApplyForces();

            float closing = Vector3.Dot(body.linearVelocity + (Physics.gravity * Time.fixedDeltaTime), way) * Time.fixedDeltaTime;
            Assert.That(closing, Is.InRange(gap - (2f * PunctureThrust.WallGap), gap), "metres it covers in the step");
        }

        private sealed class Jet : IPunctureJet
        {
            public Jet(Rigidbody body, IReadOnlyList<CanisterHole> holes)
            {
                JetBody = body;
                Holes = holes;
            }

            public Rigidbody JetBody { get; }

            public float JetKilograms => 1f;

            /// <summary>All but empty: it is still a jet, and hardly pushes.</summary>
            public float GaugeKpa => 0.001f;

            public IReadOnlyList<CanisterHole> Holes { get; }
        }

        [TestCase(OxygenTank)]
        [TestCase("Assets/Content/WorldObjects/Items/Functional/Generic/Tanks/EmergencyOxygenTank.prefab")]
        [TestCase("Assets/Content/WorldObjects/Items/Functional/Generic/Tanks/PlasmaTank.prefab")]
        public void HoledHandheldTank_IsAllButEmpty_WithinTenSeconds(string prefab)
        {
            using AtmosSimulation air = Room(out TileCoord cell);
            AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(air);
            TileCoord away = new(cell.MapId, 500, 500);
            GasTankItemExtension tank = Spawn(prefab).GetComponent<GasTankItemExtension>();
            tank.ServerInitialize();
            float whole = tank.Contents.TotalMoles;
            tank.ServerPuncture(tank.transform.position + (Vector3.right * 0.1f), Vector3.right);
            for (float t = 0f; t < 10f; t += AtmosConstants.TickInterval)
                tank.ServerTickAt(cells, away, AtmosConstants.TickInterval);

            Assert.Less(tank.Contents.TotalMoles, whole * 0.1f);
        }

        [Test]
        public void HoledVessels_PastTheGrid_EmptyIntoSpace()
        {
            using AtmosSimulation air = Room(out TileCoord cell);
            AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(air);
            TileCoord away = new(cell.MapId, 500, 500);

            GasTankItemExtension tank = Spawn(OxygenTank).GetComponent<GasTankItemExtension>();
            tank.ServerInitialize();
            float whole = tank.Contents.TotalMoles;
            tank.ServerTickAt(cells, away, AtmosConstants.TickInterval);
            Assert.AreEqual(whole, tank.Contents.TotalMoles, "a whole one holds");

            tank.ServerPuncture(tank.transform.position + Vector3.right * 0.1f, Vector3.right);
            float gauge = tank.GaugeKpa;
            for (int i = 0; i < 20; i++)
                tank.ServerTickAt(cells, away, AtmosConstants.TickInterval);
            Assert.Less(tank.Contents.TotalMoles, whole);
            Assert.Less(tank.GaugeKpa, gauge + CanisterRelease.AtmosphereKpa, "and its push runs down");
            Assert.Greater(tank.LeakFlow, 0f);

            GasCanister canister = Spawn(Canisters + "CanisterNitrogen.prefab").GetComponent<GasCanister>();
            canister.ServerInitialize();
            canister.transform.position = new Vector3(500f, 0f, 500f);
            float full = canister.Contents.TotalMoles;
            canister.ServerSetValveOpen(true);
            canister.ServerTick(cells, AtmosConstants.TickInterval);
            Assert.AreEqual(full, canister.Contents.TotalMoles, "an open valve waits for the map's air");
            canister.ServerPuncture(canister.transform.position + Vector3.right * 0.3f, Vector3.right);
            canister.ServerTick(cells, AtmosConstants.TickInterval);
            Assert.Less(canister.Contents.TotalMoles, full);
        }

        [Test]
        public void VesselOverAWall_LeaksIntoTheRoomBesideIt()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            using AtmosSimulation air = AtmosTestFixtures.CreateSealedRoomSimulation(context, 3, out int map);
            TileCoord open = new(map, 1, 2);
            TileCoord wall = new(map, 0, 2);
            Assert.AreEqual(open, VesselAir.TileFor(air, open, new Vector3(1f, 0f, 2f)));
            Assert.AreEqual(open, VesselAir.TileFor(air, wall, new Vector3(0.45f, 0f, 2f)));
        }

        private AtmosSimulation Room(out TileCoord cell)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(context, new Vector3(5, 0, 5));
            var air = new AtmosSimulation(context.Query, context.Map.MapId, AtmosConstants.DefaultGasCount);
            air.CreateChunk(new TileChunkRef { MapId = context.Map.MapId, ChunkKey = Vector2Int.zero, Origin = Vector3.zero });
            cell = new TileCoord(context.Map.MapId, 5, 5);
            air.UpdateCell(cell);
            return air;
        }

        private GameObject Spawn(string path)
        {
            GameObject go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path), new Vector3(5f, 0f, 5f), Quaternion.identity);
            _instantiated.Add(go);
            return go;
        }

        private Transform Vessel()
        {
            var go = new GameObject("Vessel");
            _instantiated.Add(go);
            return go.transform;
        }

        private static List<CanisterHole> Holes(params (Vector3 Point, Vector3 Normal)[] holes)
        {
            var list = new List<CanisterHole>();
            foreach ((Vector3 point, Vector3 normal) in holes)
                list.Add(new CanisterHole { LocalPoint = point, LocalNormal = normal });
            return list;
        }
    }
}
