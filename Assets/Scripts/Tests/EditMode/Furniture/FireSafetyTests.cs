using System.Collections.Generic;
using EditorTests.Atmospherics;
using NUnit.Framework;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Audio;
using SS3D.Systems.Electricity;
using SS3D.Systems.Furniture.FireSafety;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>Firelocks, fire alarms and emergency beacons (design/atmospherics.md §5).</summary>
    public sealed class FireSafetyTests
    {
        private const string Structures = "Assets/Content/WorldObjects/Structures/";
        private const string Tiles = "Assets/Content/Data/TileMap/Resources/Structures/";

        private static readonly Vector3 Cell = new(3, 0, 3);

        private readonly List<GameObject> _objects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _objects)
            {
                if (go != null)
                    Object.DestroyImmediate(go);
            }

            _objects.Clear();
        }

        [Test]
        public void StationAir_IsSafe()
        {
            Assert.That(AirHazard.Evaluate(Air()), Is.EqualTo(AirAlarmState.None));
            Assert.That(AirHazard.EvaluateWithMargin(Air()), Is.EqualTo(AirAlarmState.None), "a shut firelock can open again on station air");
        }

        [TestCase(79f, 0.21f, 0f, 0f, 293f, AirAlarmState.LowPressure)]
        [TestCase(151f, 0.21f, 0f, 0f, 293f, AirAlarmState.HighPressure)]
        [TestCase(101f, 0.17f, 0f, 0f, 293f, AirAlarmState.LowOxygen)]
        [TestCase(101f, 0.21f, 0.02f, 0f, 293f, AirAlarmState.HighCarbonDioxide)]
        [TestCase(101f, 0.21f, 0f, 0.01f, 293f, AirAlarmState.HighPlasma)]
        [TestCase(101f, 0.21f, 0f, 0f, 330f, AirAlarmState.HighTemperature)]
        [TestCase(101f, 0.21f, 0f, 0f, 250f, AirAlarmState.LowTemperature)]
        public void EachHazard_IsItsOwnFlag(float kpa, float oxygen, float co2, float plasma, float kelvin, AirAlarmState expected)
        {
            Assert.That(AirHazard.Evaluate(Air(kpa, oxygen, co2, plasma, kelvin)), Is.EqualTo(expected));
        }

        [TestCase(82f, 293f)]
        [TestCase(101f, 321.5f)]
        [TestCase(101f, 262f)]
        public void AirJustBackInsideALimit_DoesNotOpenAShutFirelock(float kpa, float kelvin)
        {
            AtmosAreaSample air = Air(kpa, kelvin: kelvin);
            Assert.That(AirHazard.Evaluate(air), Is.EqualTo(AirAlarmState.None));
            Assert.That(AirHazard.EvaluateWithMargin(air), Is.Not.EqualTo(AirAlarmState.None));
        }

        [Test]
        public void Tile_IsDangerousOnceItsAirIs_AndAnEmptiedTileIsToo()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            using AtmosSimulation sim = AtmosTestFixtures.CreateSealedRoomSimulation(context, 5, out int map);
            TileCoord middle = new(map, 3, 3);
            Assert.That(AirHazard.TileIsDangerous(sim, middle, false), Is.False, "the room starts on station air");

            sim.DebugAddMoles(middle, AtmosConstants.Plasma, 5f);
            Assert.That(AirHazard.TileIsDangerous(sim, middle, false), Is.True, "plasma");

            TileCoord emptied = new(map, 2, 2);
            foreach (GasId gas in new GasId[] { AtmosConstants.Oxygen, AtmosConstants.Nitrogen, AtmosConstants.CarbonDioxide, AtmosConstants.Plasma })
                sim.TryRemoveMoles(emptied, gas, 10000f, out _, out _);
            Assert.That(AirHazard.TileIsDangerous(sim, emptied, false), Is.True, "vacuum");
            Assert.That(AirHazard.TryRead(sim, emptied, out AtmosAreaSample airless), Is.True, "an alarm there has a reading");
            Assert.That(AirHazard.Evaluate(airless) & AirAlarmState.LowPressure, Is.EqualTo(AirAlarmState.LowPressure), "and rings");
            Assert.That(AirHazard.TryRead(sim, new TileCoord(map, 0, 3), out _), Is.False, "a wall has none");

            Assert.That(AirHazard.TileIsDangerous(sim, new TileCoord(map, 0, 3), false), Is.False, "a wall");
            Assert.That(AirHazard.TileIsDangerous(sim, new TileCoord(map, 40, 40), false), Is.False, "open space");
        }

        [TestCase(false, false, 0f, false)]
        [TestCase(false, true, 0f, true)]
        [TestCase(true, true, 60f, true)]
        [TestCase(true, false, 1f, true)]
        [TestCase(true, false, 4f, false)]
        public void Firelock_ShutsAtOnceAndOpensOnceSafeForAWhile(bool isShut, bool wantsShut, float secondsSafe, bool expected)
        {
            Assert.That(Firelock.ShouldBeShut(isShut, wantsShut, secondsSafe), Is.EqualTo(expected));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ShutFirelock_SealsItsTile_WithOrWithoutAnAirlock(bool withOpenAirlock)
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, Cell);
            if (withOpenAirlock)
            {
                TileObjectSo airlock = ShutterTile(TileLayer.Turf, "TestAirlock", open: true);
                airlock.genericType = TileObjectGenericType.Door;
                Assert.IsTrue(context.Construction.TryPlaceTile(airlock, Cell, Direction.North, false).Success);
            }

            TileObjectSo tile = ShutterTile(TileLayer.Firelock, "TestFirelock", open: true);
            PlaceResult placed = context.Construction.TryPlaceTile(tile, Cell, Direction.North, false);
            Assert.IsTrue(placed.Success, "a firelock shares the airlock's tile");
            TestShutter shutter = placed.Instance.GetComponent<TestShutter>();

            TileCoord coord = context.Query.WorldToTile(Cell, context.Map.MapId);
            Assert.IsTrue(context.Query.TryGetOccupancy(coord, out TileOccupancy open));
            Assert.That(open.BlockedEdges, Is.Zero, "an open firelock lets the air by");

            shutter.Open = false;
            Assert.IsTrue(context.Query.TryGetOccupancy(coord, out TileOccupancy shut));
            Assert.That(shut.BlockedEdges, Is.EqualTo(0b1111));
            Assert.That(shut.IsAirtight, Is.True);
            Assert.That(shut.BlocksVision, Is.True);
            Assert.That(AirHazard.HasRoomAir(shut), Is.False, "the air shut in with it is nobody's");
        }

        [Test]
        public void Firelock_NeedsAPlenumAndNoWall()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileObjectSo tile = TileMapTestUtilities.CreateTileSo(TileLayer.Firelock, "Firelock");
            Assert.That(context.Construction.TryPreviewTile(tile, Cell, Direction.North, false).CanBuild, Is.False, "over nothing");

            TileMapTestUtilities.PlacePlenum(context, Cell);
            Assert.That(context.Construction.TryPreviewTile(tile, Cell, Direction.North, false).CanBuild, Is.True);

            TileMapTestUtilities.PlaceAirtightWall(context, Cell);
            CollectionAssert.Contains(context.Construction.TryPreviewTile(tile, Cell, Direction.North, false).Failures,
                BuildFailReason.NoFirelockInWalls);
        }

        [Test]
        public void WallOnAFirelock_IsBlocked_AndReplacingTheTurfWithOneClearsIt()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, Cell);
            TileObjectSo tile = TileMapTestUtilities.CreateTileSo(TileLayer.Firelock, "Firelock");
            Assert.IsTrue(context.Construction.TryPlaceTile(tile, Cell, Direction.North, false).Success);

            TileObjectSo wall = TileMapTestUtilities.CreateTileSo(TileLayer.Turf, "NewWall");
            wall.genericType = TileObjectGenericType.Wall;
            CollectionAssert.Contains(context.Construction.TryPreviewTile(wall, Cell, Direction.North, false).Failures,
                BuildFailReason.NoWallsOnFirelock);

            Assert.IsTrue(context.Construction.TryPlaceTile(wall, Cell, Direction.North, true).Success);
            Assert.IsTrue(TileMapTestUtilities.IsLayerEmpty(context.Map, TileLayer.Firelock, Cell), "the firelock went with the doorway");
        }

        [Test]
        public void DeletingADoor_DeletesItsFirelockToo()
        {
            TileMapTestUtilities.MapContext context = TileMapTestUtilities.CreateContext(_objects);
            TileMapTestUtilities.PlacePlenum(context, Cell);
            TileObjectSo tile = TileMapTestUtilities.CreateTileSo(TileLayer.Firelock, "Firelock");
            Assert.IsTrue(context.Construction.TryPlaceTile(tile, Cell, Direction.North, false).Success);

            List<MapEditorDeleteTarget> targets = new();
            MapEditorDeleteTargeting.Resolve(MapEditorSubcategory.Doors, Direction.North, context.Map.GetTileLocations(Cell), targets);
            Assert.That(targets, Has.Count.EqualTo(1));
            Assert.That(MapEditorCatalogHeuristics.ClassifyTile(TileLayer.Firelock, TileObjectGenericType.Door), Is.EqualTo(MapEditorSubcategory.Doors));
        }

        [TestCase("Firelock", true)]
        [TestCase("FirelockGlass", false)]
        public void FirelockAsset_IsADoorOnItsOwnLayer_SightThroughOnlyTheWindow(string name, bool blocksVision)
        {
            TileObjectSo tile = AssetDatabase.LoadAssetAtPath<TileObjectSo>(Tiles + "Doors/FirelockVariants/" + name + ".asset");
            Assert.That(tile.layer, Is.EqualTo(TileLayer.Firelock));
            Assert.That(tile.genericType, Is.EqualTo(TileObjectGenericType.Door));
            Assert.That(tile.blocksVision, Is.EqualTo(blocksVision));

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Structures + "Doors/" + name + ".prefab");
            SerializedObject firelock = new(prefab.GetComponent<Firelock>());
            BoxCollider blocker = (BoxCollider)firelock.FindProperty("_blocker").objectReferenceValue;
            Assert.That(blocker.gameObject.activeSelf, Is.False, "a firelock spawns open");
            Assert.That(firelock.FindProperty("_animator").objectReferenceValue, Is.Not.Null);
        }

        [TestCase("Firelock")]
        [TestCase("FirelockGlass")]
        public void Firelock_OpenPose_IsALowSillInTheDoorway(string name)
        {
            AnimationClip opening = AssetDatabase.LoadAssetAtPath<AnimationClip>(Structures + "Doors/" + name + "Opening.anim");
            GameObject door = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Structures + "Doors/" + name + ".prefab"));
            _objects.Add(door);
            opening.SampleAnimation(door, 0f);
            Assert.That(Highest(door), Is.GreaterThan(1.9f), "shut, it fills the doorway");
            opening.SampleAnimation(door, opening.length);
            Assert.That(Highest(door), Is.InRange(0.02f, 0.08f), "open, its top shows as a low sill in the floor");
        }

        [Test]
        public void FireAlarmAndBeacon_AreWired()
        {
            GameObject alarm = AssetDatabase.LoadAssetAtPath<GameObject>(Structures + "WallMounts/FireAlarm.prefab");
            SerializedObject controller = new(alarm.GetComponent<FireAlarmController>());
            Assert.That(controller.FindProperty("_powerConsumer").objectReferenceValue, Is.Not.Null);
            Assert.That(controller.FindProperty("_emissiveRenderers").arraySize, Is.EqualTo(1));
            AssertGlows(controller);
            Assert.That(alarm.GetComponent<AmbientLoopSource>().Kind, Is.EqualTo(AmbientLoopKind.FireAlarm));
            Assert.That(alarm.GetComponent<BoxCollider>(), Is.Not.Null, "something to click");

            GameObject beacon = AssetDatabase.LoadAssetAtPath<GameObject>(Structures + "WallMounts/EmergencyBeacon.prefab");
            SerializedObject lamp = new(beacon.GetComponent<EmergencyBeacon>());
            Assert.That(lamp.FindProperty("_rotor").objectReferenceValue, Is.Not.Null);
            Assert.That(lamp.FindProperty("_lights").arraySize, Is.EqualTo(2));
            AssertGlows(lamp);
            foreach (Light light in beacon.GetComponentsInChildren<Light>(true))
                Assert.That(light.enabled, Is.False, "dark until something happens");
        }

        [Test]
        public void AreaCrisis_LastsWhileAnyBeaconWarns()
        {
            AreaId room = new(901);
            object first = new(), second = new();
            AreaCrisis.Raise(first, room);
            AreaCrisis.Raise(second, room);
            AreaCrisis.Clear(first);
            Assert.That(AreaCrisis.IsIn(room), Is.True, "one beacon still turns");
            Assert.That(AreaCrisis.IsIn(new AreaId(902)), Is.False);
            AreaCrisis.Clear(second);
            Assert.That(AreaCrisis.IsIn(room), Is.False);
        }

        [Test]
        public void AreaCrisis_TellsTheAreasItChanges_AndOnlyThem()
        {
            AreaId room = new(901), next = new(902);
            object beacon = new();
            List<AreaId> told = new();
            AreaCrisis.Changed += told.Add;
            try
            {
                AreaCrisis.Raise(beacon, room);
                AreaCrisis.Raise(beacon, room);
                Assert.That(told, Is.EqualTo(new[] { room }), "a beacon that keeps warning says so once");
                AreaCrisis.Raise(beacon, next);
                AreaCrisis.Clear(beacon);
                AreaCrisis.Clear(beacon);
                Assert.That(told, Is.EqualTo(new[] { room, room, next, next }), "the room it left, the one it warns about, and that one again at the end");
            }
            finally
            {
                AreaCrisis.Changed -= told.Add;
                AreaCrisis.Clear(beacon);
            }
        }

        [TestCase(0.01f, 293f, true)]
        [TestCase(0f, 330f, true)]
        [TestCase(0f, 310f, false)]
        public void FireAlarm_TripsOnFlameOrHeat(float burn, float kelvin, bool expected)
        {
            Assert.That(FireAlarmController.IsFire(burn, kelvin), Is.EqualTo(expected));
        }

        // One slot lit, as the component caches it: the toon shader has no _EMISSION keyword to filter on.
        private static void AssertGlows(SerializedObject fixture)
        {
            Renderer renderer = (Renderer)fixture.FindProperty("_emissiveRenderers").GetArrayElementAtIndex(0).objectReferenceValue;
            EmissiveMaterialSlots slots = new();
            slots.Cache(new Renderer[] { renderer }, AirAlarmController.GlowsWhenPowered);
            Assert.That(slots.Count, Is.EqualTo(1), renderer.name + " has one glowing slot");
        }

        private static AtmosAreaSample Air(float kpa = 101f, float oxygen = 0.21f, float co2 = 0f, float plasma = 0f, float kelvin = 293.15f) =>
            new(1, kpa, oxygen, 1f - oxygen - co2 - plasma, co2, plasma, kelvin);

        // Latch tops stand 0.03 m over their bones (the shut shutter is 2.03 m tall, its latch bones at 2.0).
        private static float Highest(GameObject door)
        {
            float highest = float.NegativeInfinity;
            foreach (Transform bone in door.GetComponentInChildren<SkinnedMeshRenderer>().bones)
                highest = Mathf.Max(highest, bone.position.y);

            return highest + 0.03f;
        }

        private TileObjectSo ShutterTile(TileLayer layer, string name, bool open)
        {
            GameObject prefab = new(name);
            prefab.AddComponent<PlacedTileObject>();
            prefab.AddComponent<TestShutter>().Open = open;
            _objects.Add(prefab);
            return TileMapTestUtilities.CreateTileSo(layer, name, prefab, "fire-safety-" + name);
        }

        private sealed class TestShutter : MonoBehaviour, IDynamicTileOccupant
        {
            public bool Open;

            public bool IsOpen => Open;
        }
    }
}
