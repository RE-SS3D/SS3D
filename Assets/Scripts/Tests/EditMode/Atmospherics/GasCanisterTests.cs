using System.Collections.Generic;
using System.Reflection;
using FishNet.Serializing;
using NUnit.Framework;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Combat;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Atmospherics
{
    /// <summary>Gas canisters (gas-canisters.plan.md): /tg/'s valve and gas_leaker numbers, holes and the burst.</summary>
    public sealed class GasCanisterTests
    {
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

        [TestCase(5000f, CanisterLevelLamps.Level.Full)]
        [TestCase(3000f, CanisterLevelLamps.Level.Half)]
        [TestCase(600f, CanisterLevelLamps.Level.Low)]
        [TestCase(5f, CanisterLevelLamps.Level.Empty)]
        public void LevelLamps_LightAtTgPressures(float kpa, CanisterLevelLamps.Level expected) =>
            Assert.AreEqual(expected, CanisterLevelLamps.LevelOf(kpa));

        // Guards the mesh's slot order and palette rows, which a re-export could move.
        [Test]
        public void LevelLamps_LightOneFaceOfEveryPortableCanister([Values(
            "CanisterAir", "CanisterCarbonDioxide", "CanisterGeneric", "CanisterNitrogen", "CanisterOxygen", "CanisterPlasma")] string prefab)
        {
            GameObject canister = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + prefab + ".prefab"));
            _instantiated.Add(canister);
            Mesh mesh = canister.GetComponent<MeshFilter>().sharedMesh;
            float[] kpaOf = { 0f, 600f, 3000f, 5000f };
            float lastHeight = float.NegativeInfinity;
            for (int level = 0; level < kpaOf.Length; level++)
            {
                CanisterLevelLamps.Show(canister, CanisterLevelLamps.LevelOf(kpaOf[level]));
                Texture2D glow = (Texture2D)canister.GetComponent<MeshRenderer>().sharedMaterials[1].GetTexture("_EmissionMap");
                HashSet<float> litRows = new();
                Color lamp = default;
                float height = 0f;
                foreach (int vertex in mesh.GetIndices(1))
                {
                    Vector2 uv = mesh.uv[vertex];
                    if (glow.GetPixelBilinear(uv.x, uv.y).maxColorComponent < 0.2f)
                        continue;

                    litRows.Add(uv.y);
                    lamp = glow.GetPixelBilinear(uv.x, uv.y);
                    height = canister.transform.TransformPoint(mesh.vertices[vertex]).y;
                }

                Assert.AreEqual(level == 0 ? 0 : 1, litRows.Count, $"{prefab}: one lamp at {kpaOf[level]} kPa, none when empty");
                if (level == 0)
                    continue;

                Assert.Greater(height, lastHeight, "a fuller canister lights a higher lamp");
                Assert.AreEqual(level == 1, lamp.g > lamp.r, "only the low lamp is green");
                Assert.AreEqual(level == 3, lamp.r > lamp.g * 3f, "only the full lamp is red");
                lastHeight = height;
            }
        }

        // Guards the mesh: the lit faces once lay 0.3 mm behind the dark ones, so no lamp ever showed.
        [Test]
        public void LevelLamps_LieInFrontOfTheirDarkFaces([Values(
            "CanisterAir", "CanisterCarbonDioxide", "CanisterGeneric", "CanisterNitrogen", "CanisterOxygen", "CanisterPlasma")] string prefab)
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + prefab + ".prefab").GetComponent<MeshFilter>().sharedMesh;
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            int[] casing = mesh.GetIndices(0);
            foreach (int lamp in mesh.GetIndices(1))
            {
                float nearest = float.PositiveInfinity;
                float inFront = 0f;
                foreach (int dark in casing)
                {
                    Vector3 offset = vertices[lamp] - vertices[dark];
                    if (Vector3.Dot(normals[lamp], normals[dark]) < 0.99f || offset.sqrMagnitude >= nearest)
                        continue;

                    nearest = offset.sqrMagnitude;
                    inFront = Vector3.Dot(offset, normals[lamp]);
                }

                Assert.Greater(inFront, 0.001f, $"{prefab}: a lamp's lit face needs to clear its dark face by over 1 mm");
            }
        }

        [Test]
        public void Release_StopsAtTheTarget_AndNeedsTenKpaOfFriction()
        {
            Assert.AreEqual(0f, CanisterRelease.ReleaseMoles(4500f, 101.325f, 101.325f, 2.5f, 293.15f, 1f, 0.5f));
            Assert.AreEqual(0f, CanisterRelease.ReleaseMoles(105f, 100f, 1000f, 2.5f, 293.15f, 1f, 0.5f), "under 10 kPa of push");
            float moles = CanisterRelease.ReleaseMoles(4500f, 50f, 101.325f, 2.5f, 293.15f, 1f, 0.5f);
            float expected = (101.325f - 50f) * 1000f * 2.5f / (8.314f * 293.15f);
            Assert.AreEqual(expected, moles, expected * 0.01f, "a /tg/ tick fills the tile to the release pressure");
        }

        [Test]
        public void Release_NeverPassesHalfwayToTheSource()
        {
            float moles = CanisterRelease.ReleaseMoles(300f, 100f, 2000f, 2.5f, 293.15f, 1f, 0.5f);
            float halfway = 100f * 1000f * 2.5f / (8.314f * 293.15f);
            Assert.AreEqual(halfway, moles, halfway * 0.01f);
        }

        [Test]
        public void Release_ScalesFromTheTgTickToOurs()
        {
            float tg = CanisterRelease.ReleaseMoles(4500f, 0f, 101.325f, 2.5f, 293.15f, 1f, CanisterRelease.TgTickSeconds);
            float ours = CanisterRelease.ReleaseMoles(4500f, 0f, 101.325f, 2.5f, 293.15f, 1f, AtmosConstants.TickInterval);
            Assert.AreEqual(tg * AtmosConstants.TickInterval / CanisterRelease.TgTickSeconds, ours, 0.001f);
        }

        [Test]
        public void LeakRate_FollowsTgGasLeaker()
        {
            float canister = CanisterRelease.CanisterLeakRate;
            float failure = CanisterRelease.CanisterFailureIntegrity;
            Assert.AreEqual(0f, CanisterRelease.LeakRate(1f, failure, canister, 0), "an intact casing holds");
            Assert.AreEqual(0f, CanisterRelease.LeakRate(0.9f, failure, canister, 0), "/tg/ still at 94%, above its 90%");
            Assert.AreEqual((1f - failure) * canister, CanisterRelease.LeakRate(0f, failure, canister, 0), 1e-6f,
                "at the break /tg/'s integrity is its failure share");
            Assert.AreEqual(canister * CanisterRelease.HoleLeakShare, CanisterRelease.LeakRate(1f, failure, canister, 1), 1e-6f,
                "the first hole leaks before the casing wears through");
            Assert.AreEqual(CanisterRelease.LeakRate(1f, failure, canister, 1),
                CanisterRelease.LeakRate(1f, failure, canister, CanisterRelease.MaxHoles), "more holes don't raise the floor");
            Assert.Greater(CanisterRelease.LeakRate(0.2f, failure, canister, CanisterRelease.MaxHoles),
                CanisterRelease.LeakRate(0.6f, failure, canister, CanisterRelease.MaxHoles),
                "past the floor, /tg/'s curve still speeds the leak up as the casing wears");
        }

        [Test]
        public void Contents_FillToPressure()
        {
            var contents = new CanisterContents(2f);
            contents.Fill(4559.6f, new[] { 1f, 3f, 0f, 0f });
            Assert.AreEqual(4559.6f, contents.PressureKpa, 0.5f);
            Assert.AreEqual(0.25f, contents.Moles[0] / contents.TotalMoles, 0.001f);
            Assert.AreEqual(1, contents.DominantGas());
        }

        [Test]
        public void Canister_SpawnsHalfFull_AtTgPressure()
        {
            GasCanister canister = Spawn("CanisterPlasma", out _, out AtmosSimulation turf);
            using (turf)
            {
                Assert.AreEqual(CanisterRelease.AtmosphereKpa * 45f, canister.Contents.PressureKpa, 1f);
                Assert.AreEqual(AtmosConstants.Plasma.Value, canister.Gas);
            }
        }

        [Test]
        public void OpenValve_FillsTheTileTowardTheReleasePressure()
        {
            GasCanister canister = Spawn("CanisterOxygen", out TileCoord cell, out AtmosSimulation turf);
            using (turf)
            {
                AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(turf);
                float room = turf.GetCellPressure(cell);
                canister.ServerSetReleasePressure(300f);
                canister.ServerTick(cells, AtmosConstants.TickInterval);
                Assert.AreEqual(room, turf.GetCellPressure(cell), 0.001f, "a closed valve holds");

                canister.ServerSetValveOpen(true);
                for (int i = 0; i < 8; i++)
                    canister.ServerTick(cells, AtmosConstants.TickInterval);

                Assert.Greater(turf.GetCellPressure(cell), 280f);
                Assert.LessOrEqual(turf.GetCellPressure(cell), 300f + 0.5f, "never past the release pressure");
                Assert.Greater(canister.ValveFlow, 0f);
                Assert.IsTrue(canister.IsLoopRunning);
            }
        }

        [Test]
        public void DraggedCanister_VentsWhereItStands()
        {
            GasCanister canister = Spawn("CanisterPlasma", out TileCoord placedOn, out AtmosSimulation turf, new Vector3(6, 0, 5));
            using (turf)
            {
                AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(turf);
                TileCoord draggedTo = new(placedOn.MapId, 6, 5);
                canister.transform.position = new Vector3(6.2f, 0f, 4.9f);
                canister.ServerSetReleasePressure(300f);
                canister.ServerSetValveOpen(true);
                canister.ServerTick(cells, AtmosConstants.TickInterval);

                Assert.Greater(turf.GetMoles(draggedTo, AtmosConstants.Plasma), 0f, "it vents where it stands");
                Assert.AreEqual(0f, turf.GetMoles(placedOn, AtmosConstants.Plasma), "not where it was placed");
            }
        }

        [Test]
        public void Shot_PunchesAHole_ThatLeaksIntoTheTile()
        {
            GasCanister canister = Spawn("CanisterAir", out TileCoord cell, out AtmosSimulation turf);
            using (turf)
            {
                AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(turf);
                BreakableDevice device = canister.GetComponent<BreakableDevice>();
                Vector3 point = canister.transform.position + new Vector3(0.3f, 0.5f, 0f);
                Assert.IsTrue(device.ServerApplyDamage(9f, StructuralDamageSource.Ranged, point, Vector3.right,
                    StructuralDamageKind.Piercing));
                Assert.AreEqual(1, canister.Holes.Count);
                Assert.AreEqual(Vector3.right, canister.Holes[0].LocalNormal);

                float before = canister.Contents.TotalMoles;
                canister.ServerTick(cells, AtmosConstants.TickInterval);
                Assert.Less(canister.Contents.TotalMoles, before);
                Assert.Greater(turf.GetCellPressure(cell), 0f);
                Assert.Greater(canister.LeakFlow, 0f);
            }
        }

        [Test]
        public void BluntClub_DentsWithoutAHole()
        {
            GasCanister canister = Spawn("CanisterAir", out _, out AtmosSimulation turf);
            using (turf)
            {
                canister.GetComponent<BreakableDevice>().ServerApplyDamage(20f, StructuralDamageSource.Melee,
                    canister.transform.position + Vector3.up * 0.5f, Vector3.right, StructuralDamageKind.Blunt);
                Assert.AreEqual(0, canister.Holes.Count);
            }
        }

        [Test]
        public void Breaking_BurstsEverythingIntoTheTile()
        {
            GasCanister canister = Spawn("CanisterPlasma", out TileCoord cell, out AtmosSimulation turf);
            using (turf)
            {
                AtmosLedgerSite cells = AtmosTestFixtures.Ledgered(turf);
                float moles = canister.Contents.TotalMoles;
                BreakableDevice device = canister.GetComponent<BreakableDevice>();
                device.ServerApplyDamage(device.MaxIntegrity * 2f, StructuralDamageSource.Blast);
                Assert.IsTrue(canister.IsBurst);
                Assert.IsFalse(canister.IsLoopRunning);

                canister.ServerTick(cells, AtmosConstants.TickInterval);
                Assert.AreEqual(0f, canister.Contents.TotalMoles, 0.01f);
                Assert.AreEqual(moles, turf.GetMoles(cell, AtmosConstants.Plasma), moles * 0.001f);

                canister.ServerSetValveOpen(true);
                Assert.IsFalse(canister.IsValveOpen, "a burst canister has no valve to open");
            }
        }

        [Test]
        public void Jets_TakeTheirTintFromTheGasVisualProfile()
        {
            var glowing = new GasVisualProfile { EmissionColor = new Color(0.1f, 0.9f, 0.2f, 1f), EmissionIntensity = 1f };
            var fogging = new GasVisualProfile { ScatterColor = new Color(0.6f, 0.4f, 0.1f, 1f), ScatterStrength = 2f };
            Color glow = CanisterLeakVfx.JetColor(glowing);
            Color fog = CanisterLeakVfx.JetColor(fogging);
            Assert.AreEqual(new Vector3(0.1f, 0.9f, 0.2f), new Vector3(glow.r, glow.g, glow.b), "a new glowing gas jets in its glow");
            Assert.AreEqual(new Vector3(0.6f, 0.4f, 0.1f), new Vector3(fog.r, fog.g, fog.b), "a new fogging gas jets in its fog");
            Assert.Greater(CanisterLeakVfx.JetColor(GasVisualProfile.Invisible).a, 0f, "a clear gas still shows a vapour");
        }

        [Test]
        public void Blast_WearsTheCasing_WithoutPunchingAHole()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + "CanisterAir.prefab");
            Assert.IsNotNull(prefab, "CanisterAir");
            TileObjectSo so = TileMapTestUtilities.CreateTileSo(TileLayer.FurnitureBase, "CanisterAir", prefab, "EditModeTest_CanisterAir");
            Vector3 position = new(2f, 0f, 2f);
            Assert.IsTrue(context.Map.PlaceTileObject(so, position, Direction.North, true, false, false, out GameObject go));
            _instantiated.Add(go);
            GasCanister canister = go.GetComponent<GasCanister>();
            canister.ServerInitialize();
            go.GetComponent<CanisterDamageLink>().Bind();
            BreakableDevice device = go.GetComponent<BreakableDevice>();
            float before = device.Integrity;

            new StructuralDamageService(context.Query, context.Construction).TryApplyStructuralDamage(
                context.Query.WorldToTile(position), device.MaxIntegrity * 0.3f, StructuralDamageSource.Blast);

            Assert.Less(device.Integrity, before, "the blast reaches the canister standing on the tile");
            Assert.AreEqual(0, canister.Holes.Count, "a blast has no point of impact, so it leaves no hole");
            Assert.IsFalse(canister.IsBurst);
        }

        [Test]
        public void RifleRounds_BurstACanisterOnTheTwelfth()
        {
            GasCanister canister = Spawn("CanisterOxygen", out _, out AtmosSimulation turf);
            using (turf)
            {
                BreakableDevice device = canister.GetComponent<BreakableDevice>();
                for (int round = 1; round < 12; round++)
                {
                    device.ServerApplyDamage(RangedWeaponProfile.BulletRifleForce, StructuralDamageSource.Ranged,
                        canister.transform.position + Vector3.up, Vector3.forward, StructuralDamageKind.Piercing);
                }

                Assert.IsFalse(canister.IsBurst, "eleven rifle rounds leave it standing");
                device.ServerApplyDamage(RangedWeaponProfile.BulletRifleForce, StructuralDamageSource.Ranged,
                    canister.transform.position + Vector3.up, Vector3.forward, StructuralDamageKind.Piercing);
                Assert.IsTrue(canister.IsBurst, "/tg/: the twelfth round bursts it");
            }
        }

        [Test]
        public void Setup_SavesValveAndReleasePressureOnly()
        {
            GasCanister canister = Spawn("CanisterAir", out _, out AtmosSimulation turf);
            using (turf)
            {
                Assert.IsNull(canister.CaptureSetup(), "an untouched canister saves nothing");
                canister.ServerSetReleasePressure(500f);
                canister.ServerSetValveOpen(true);
                string json = canister.CaptureSetup();

                canister.RestoreSetup(null);
                Assert.IsFalse(canister.IsValveOpen);
                canister.RestoreSetup(json);
                Assert.IsTrue(canister.IsValveOpen);
                Assert.AreEqual(500f, canister.ReleasePressureKpa, 0.01f);

                canister.ServerSetReleasePressure(1e6f);
                Assert.AreEqual(CanisterRelease.MaxReleaseKpa, canister.ReleasePressureKpa, 0.01f);
            }
        }

        [Test]
        public void PanelSnapshot_RoundTripsAndMapsBurst()
        {
            var original = new CanisterInterfaceSnapshot
            {
                MachineObjectId = 7,
                InterfaceId = MachineInterfaceIds.Canister,
                ModelLabel = "PGC-90",
                DeviceTitle = "PGC-90",
                Subtitle = "Atmospherics — Gas Canister",
                Scenario = (byte)CanisterScenario.Burst,
                ValveOpen = false,
                ReleasePressureKpa = 250f,
                TankPressureKpa = 0f,
                LimitKpa = 7500f,
                RoomPressureKpa = 180f,
                Holes = 3,
                Contents = string.Empty,
            };

            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteCanisterInterfaceSnapshot(original);
            PooledReader reader = ReaderPool.Retrieve(writer.GetArraySegment(), null);
            CanisterInterfaceSnapshot read = reader.ReadCanisterInterfaceSnapshot();
            reader.Store();
            writer.Store();

            Assert.AreEqual(original.InterfaceId, read.InterfaceId);
            Assert.AreEqual(original.RoomPressureKpa, read.RoomPressureKpa);
            Assert.AreEqual(3, read.Holes);

            CanisterInterfaceViewModel model = CanisterInterfaceSnapshotMapper.ToViewModel(read);
            Assert.IsTrue(model.ControlsLocked, "a burst canister's valve is gone");
            Assert.AreEqual("BURST", model.StatusBadgeText);
            Assert.AreEqual("Empty", model.ContentsText);
            Assert.AreEqual("250 kPa", model.ReleaseValueText);

            read.Scenario = (byte)CanisterScenario.Straining;
            model = CanisterInterfaceSnapshotMapper.ToViewModel(read);
            Assert.IsFalse(model.ControlsLocked, "opening the valve is the way out");
            Assert.AreEqual(StatusTone.Danger, model.StatusTone);
            StringAssert.Contains("7500", model.TankLabel, "the panel names what the casing holds now");

            read.Scenario = (byte)CanisterScenario.NearLimit;
            model = CanisterInterfaceSnapshotMapper.ToViewModel(read);
            Assert.AreEqual(StatusTone.Warning, model.StatusTone, "a warning before the danger");
        }

        [Test]
        public void Panel_OptimisticStepperStaysInTgRange()
        {
            MachineOptimisticControlRegistry.EnsureRegistered();
            Assert.IsTrue(MachineOptimisticControlRegistry.TryGet(typeof(CanisterInterfaceViewModel), out IMachineOptimisticControlHandler handler));
            var model = new CanisterInterfaceViewModel { ReleasePressureKpa = (int)CanisterRelease.MaxReleaseKpa };
            handler.ApplyNumeric(model, MachineInterfaceControlIds.Atmos.TargetPressure, 5f, default);
            Assert.AreEqual((int)CanisterRelease.MaxReleaseKpa, model.ReleasePressureKpa);
            handler.ApplyNumeric(model, MachineInterfaceControlIds.Atmos.TargetPressure, -1f, default);
            Assert.AreEqual((int)(CanisterRelease.MaxReleaseKpa - CanisterRelease.ReleaseStepKpa), model.ReleasePressureKpa);
        }

        private GasCanister Spawn(string prefabName, out TileCoord cell, out AtmosSimulation turf,
            params Vector3[] extraFloor)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_instantiated);
            TileMapTestUtilities.PlacePlenum(context, new Vector3(5, 0, 5));
            foreach (Vector3 floor in extraFloor)
                TileMapTestUtilities.PlacePlenum(context, floor);
            turf = new AtmosSimulation(context.Query, context.Map.MapId, AtmosConstants.DefaultGasCount);
            turf.CreateChunk(new TileChunkRef { MapId = context.Map.MapId, ChunkKey = Vector2Int.zero, Origin = Vector3.zero });
            cell = new TileCoord(context.Map.MapId, 5, 5);
            turf.UpdateCell(cell);
            foreach (Vector3 floor in extraFloor)
                turf.UpdateCell(context.Query.WorldToTile(floor, context.Map.MapId));

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabFolder + prefabName + ".prefab");
            Assert.IsNotNull(prefab, prefabName);
            GameObject go = Object.Instantiate(prefab, new Vector3(5f, 0f, 5f), Quaternion.identity);
            _instantiated.Add(go);
            PlacedTileObject placed = go.GetComponent<PlacedTileObject>();
            SetField(placed, "_mapId", context.Map.MapId);
            SetField(placed, "_worldOrigin", new Vector2Int(5, 5));

            GasCanister canister = go.GetComponent<GasCanister>();
            canister.ServerInitialize();
            go.GetComponent<CanisterDamageLink>().Bind();
            return canister;
        }

        private static void SetField(object target, string name, object value)
        {
            FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, name);
            field.SetValue(target, value);
        }
    }
}
