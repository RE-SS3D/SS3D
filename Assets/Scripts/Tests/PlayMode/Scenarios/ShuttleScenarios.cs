using System.Collections;
using System.Reflection;
using FishNet;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Furniture;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Shuttles;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a shuttle built of tiles (Documents/plans/shuttle-grids.plan.md, Phase 2): it is drawn into a dock its hull must turn
    // for, a person walks and a locker is dragged through the open hatch, gas passes it, undocking opens both sides to space,
    // and in flight body and item keep their place on the deck while a blast opens the hull and nothing on the
    // station · Not cheaper because: the grid's root, tiles, the character controller, the rope, atmos and blasts only meet
    // on a live host
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Shuttles)]
    public class ShuttleScenarios : ScenarioFixture
    {
        private const string Wrench = "772da386eb7b01745913050fee544c32";

        /// <summary>The hull's walls stand this far from its middle; the room within is three tiles square.</summary>
        private const int Wall = 2;

        /// <summary>Open space, far from the room.</summary>
        private static readonly Vector3 Away = new(40f, 0f, 40f);

        /// <summary>The middle window of the room's west wall.</summary>
        private static readonly Vector3 DockTile = new(-3f, 0f, -1f);

        /// <summary>The middle of the hull's south wall, on its own map.</summary>
        private static readonly Vector3 HatchTile = new(0f, 0f, -Wall);

        private ShuttleGrid _grid;
        private TileMap _hull;

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        private static AtmosSimulation Air => SubSystems.Get<AtmosSubSystem>().Simulation;

        private TileEdge Hatch => new(TileCoord.At(HatchTile, _hull.MapId), Direction.South);

        private static TileEdge Dock => new(TileCoord.At(DockTile, TileMapRegistry.StationId), Direction.West);

        [UnityTearDown]
        public IEnumerator RemoveShuttle()
        {
            if (_grid != null && _grid.IsSpawned)
            {
                _grid.ServerDespawn();
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator Docked_PeopleFurnitureAndGasPassTheHatch_AndUndockingOpensBothSidesToSpace()
        {
            ChangesRoom = true;
            EntityInvincibility.SetServerBody(Body.NetworkObject, true);
            GridFrame place = DockFit.Pose(Hatch0(), Dock);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(place.Yaw, 0f)), Is.EqualTo(90f).Within(0.01f), "The hull has to lie turned at this dock");
            BuildShuttle(place.Position + new Vector3(-1.5f, 0f, 0.6f), place.Yaw + 12f);
            SubSystems.Get<AtmosSubSystem>().DebugAddGas(Aboard(0, 1), AtmosConstants.Plasma, 60f);
            yield return Hold(0.5f);

            Assert.AreEqual(DockRefusal.None, _grid.ServerDock(Hatch, Dock));
            yield return WaitFor(() => _grid.ServerDockPhase == DockPhase.Docked, "the shuttle docks", 12f);
            Assert.That(Vector3.Distance(_grid.Shown.PointToWorld(HatchTile), DockTile + Vector3.left), Is.LessThan(0.01f), "Hatch against dock");
            Assert.AreEqual(0f, Air.GetMoles(Station(-2, -1), AtmosConstants.Plasma), 0.001f, "Nothing passes the shut hatch");

            Tiles.CurrentMap.PlaceTileObject((TileObjectSo)Tiles.GetAsset("Locker"), new Vector3(0f, 0f, -1f), Direction.North, true, false,
                false, out GameObject locker);
            Tiles.CurrentMap.ClearTileObject(DockTile, TileLayer.Turf, Direction.North);
            _hull.ClearTileObject(HatchTile, TileLayer.Turf, Direction.North);
            yield return WaitFor(() => Air.GetMoles(Station(0, 0), AtmosConstants.Plasma) > 0.1f, "the shuttle's plasma reaches the room", 10f);

            Teleport(Body, new Vector3(-1f, Body.transform.position.y, -1f));
            Face(locker.transform.position);
            yield return Hold(0.3f);
            Assert.IsNull(Body.GetComponent<InteractionController>()
                .RunInteractionForTesting(locker, locker.transform.position, "DragInteraction", IntentType.Help), "An empty hand drags the locker");
            Draggable draggable = locker.GetComponent<Draggable>();
            yield return WaitFor(() => draggable.Dragged, "the drag starts");

            yield return Walk(_grid.Shown.PointToWorld(new Vector3(0f, 0f, 1f)));
            Assert.AreSame(_grid, Body.GetComponent<GridRider>().Grid, "Through the hatch, the body is aboard");
            Assert.That(PressureAt(Station(0, 0)), Is.GreaterThan(80f), "The joined hatch holds the air");
            Body.GetComponent<HumanoidLivingController>().CmdReleaseDrag();
            yield return WaitFor(() => !draggable.Dragged, "the dragger lets go");

            Vector3 lockerAt = _grid.Shown.PointToLocal(locker.transform.position);
            Vector3 bodyAt = _grid.Shown.PointToLocal(Body.transform.position);
            _grid.ServerUndock();
            yield return Fly(new Vector3(-2f, 0f, 0.5f), 15f, 3f);
            Assert.That(Vector3.Distance(lockerAt, _grid.Shown.PointToLocal(locker.transform.position)), Is.LessThan(0.02f), "The locker flies along");
            Assert.That(Vector3.Distance(bodyAt, _grid.Shown.PointToLocal(Body.transform.position)), Is.LessThan(0.3f), "and so does the body");

            // Furniture keeps the tile it was built on until it is bolted down again.
            PlacedTileObject placed = locker.GetComponent<PlacedTileObject>();
            Assert.AreSame(_hull, TileMaps.MapUnder(placed), "Loose, it stands on the shuttle's floor");
            Assert.IsTrue(TileRelocation.TryRegisterAtWorkCell(_hull, placed, false, locker.transform.position), "It can be secured there");
            Assert.AreEqual(_hull.MapId, placed.MapId, "and then belongs to the shuttle");
            yield return WaitFor(() => PressureAt(Station(0, 0)) < 60f && PressureAt(Aboard(0, 0)) < 60f,
                "with the hatch cut, the room and the shuttle both vent", 15f);
        }

        [UnityTest]
        public IEnumerator InFlight_WhatIsAboardKeepsItsPlace_AndABlastOpensOnlyTheHull()
        {
            ChangesRoom = true;
            EntityInvincibility.SetServerBody(Body.NetworkObject, true);
            BuildShuttle(Away, 30f);
            yield return Hold(0.5f);
            Teleport(Body, _grid.Shown.PointToWorld(new Vector3(-1f, Body.transform.position.y, 0f)));
            Item wrench = SubSystems.Get<ItemSubSystem>().SpawnItem(Wrench, _grid.Shown.PointToWorld(new Vector3(1f, 1f, 1f)), Quaternion.identity);
            yield return WaitFor(() => Body.GetComponent<GridRider>().Grid == _grid, "the body is aboard");

            // It falls while the deck is already moving off and turning under it.
            yield return Fly(new Vector3(2f, 0f, 1f), 30f, 1.5f);
            Vector3 wrenchAt = _grid.Shown.PointToLocal(wrench.transform.position);
            Vector3 bodyAt = _grid.Shown.PointToLocal(Body.transform.position);
            Assert.That(new Vector2(wrenchAt.x - 1f, wrenchAt.z - 1f).magnitude, Is.LessThan(0.6f), "The wrench lands on the deck below it");
            yield return Fly(new Vector3(6f, 0f, -3f), 120f, 4f);
            Assert.That(Vector3.Distance(wrenchAt, _grid.Shown.PointToLocal(wrench.transform.position)), Is.LessThan(0.05f), "It lies still on the deck");
            Assert.That(Vector3.Distance(bodyAt, _grid.Shown.PointToLocal(Body.transform.position)), Is.LessThan(0.3f), "The body stands still on the deck");

            float station = PressureAt(Station(0, 0));
            float aboard = PressureAt(Aboard(0, 0));
            Assert.That(aboard, Is.GreaterThan(20f), "The hull holds air in flight");
            var damage = SubSystems.Get<StructuralDamageSubSystem>();
            for (int i = 0; i < 2; i++)
            {
                damage.ResolveBlast(Aboard(0, 0), 150f, 60f);
                damage.FlushBlastDemolition();
            }

            Assert.IsFalse(TileMapRegistry.HasFloor(_hull, Vector3.zero), "The charge opens the hull");
            Assert.IsTrue(TileMapRegistry.HasFloor(Tiles.CurrentMap, Vector3.zero), "The station's tile of the same coordinates stays");
            yield return WaitFor(() => PressureAt(Aboard(1, 1)) < aboard * 0.5f, "the shuttle vents", 10f);
            Assert.That(PressureAt(Station(0, 0)), Is.EqualTo(station).Within(2f), "The station's air stays");
        }

        private static TileCoord Station(int x, int z) => new(TileMapRegistry.StationId, x, z);

        private TileCoord Aboard(int x, int z) => new(_hull.MapId, x, z);

        /// <summary>The hatch before there is a shuttle: only its place on the hull matters for the fit.</summary>
        private static TileEdge Hatch0() => new(TileCoord.At(HatchTile, TileMapRegistry.StationId), Direction.South);

        private static float PressureAt(TileCoord tile) =>
            AtmosAreaSampler.TrySampleTile(tile, Air, out AtmosAreaSample sample) ? sample.AveragePressureKpa : 0f;

        /// <summary>A walled room of tiles under a grid's root, from the platform prefab without its own boxes.</summary>
        private void BuildShuttle(Vector3 position, float yaw)
        {
            NetworkObject root = Object.Instantiate(ShuttlePrefab(), position, Quaternion.Euler(0f, yaw, 0f));
            for (int i = root.transform.childCount - 1; i >= 0; i--)
            {
                Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
            }

            _grid = root.GetComponent<ShuttleGrid>();
            typeof(ShuttleGrid).GetField("_deck", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(_grid, default(Rect));
            InstanceFinder.ServerManager.Spawn(root);
            Assert.IsTrue(Tiles.TryGetMap(_grid.Id, out _hull), "The shuttle has its own map");
            for (int x = -Wall; x <= Wall; x++)
            {
                for (int z = -Wall; z <= Wall; z++)
                {
                    Place("Plenum", x, z);
                }
            }

            for (int x = -Wall; x <= Wall; x++)
            {
                for (int z = -Wall; z <= Wall; z++)
                {
                    Place(Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) == Wall ? "SteelWall" : "TileGrey", x, z);
                }
            }

            Physics.SyncTransforms();
        }

        private void Place(string asset, int x, int z) =>
            Assert.IsTrue(_hull.PlaceTileObject((TileObjectSo)Tiles.GetAsset(asset), new Vector3(x, 0f, z), Direction.North, true, false, false, out _),
                $"{asset} places aboard at {x}, {z}");

        private static NetworkObject ShuttlePrefab()
        {
            var prefabs = InstanceFinder.NetworkManager.SpawnablePrefabs;
            for (int i = 0; i < prefabs.GetObjectCount(); i++)
            {
                NetworkObject prefab = prefabs.GetObject(true, i);
                if (prefab != null && prefab.GetComponent<ShuttleGrid>() != null)
                {
                    return prefab;
                }
            }

            Assert.Fail("A shuttle prefab is spawnable");
            return null;
        }

        /// <summary>Flies the grid by <paramref name="move"/> and <paramref name="turn"/> degrees, a pose a tick, and lets it be shown at rest.</summary>
        private IEnumerator Fly(Vector3 move, float turn, float seconds)
        {
            GridFrame from = _grid.Shown;
            uint start = InstanceFinder.TimeManager.Tick;
            float share = 0f;
            void Step()
            {
                share = Mathf.Clamp01((float)InstanceFinder.TimeManager.TicksToTime(InstanceFinder.TimeManager.Tick - start) / seconds);
                float eased = Mathf.SmoothStep(0f, 1f, share);
                _grid.ServerSetFrame(from.Position + (move * eased), from.Yaw + (turn * eased));
            }

            InstanceFinder.TimeManager.OnTick += Step;
            yield return Hold(seconds + 0.5f);
            InstanceFinder.TimeManager.OnTick -= Step;
            Assert.AreEqual(1f, share, "The flight is over");
            Assert.That(Vector3.Distance(_grid.Shown.Position, from.Position + move), Is.LessThan(0.01f), "The grid is where it was flown to");
        }

        /// <summary>Walks the host on its controller, so a wall or a step in the way stops it.</summary>
        private IEnumerator Walk(Vector3 to)
        {
            CharacterController controller = Body.GetComponent<CharacterController>();
            float until = Time.time + 8f;
            while (Time.time < until)
            {
                Vector3 left = to - Body.transform.position;
                left.y = 0f;
                if (left.magnitude < 0.1f)
                {
                    yield break;
                }

                controller.Move(Vector3.ClampMagnitude(left, 1.4f * Time.deltaTime));
                yield return null;
            }

            Assert.Fail($"The body walks to {to}, and is stopped at {Body.transform.position}");
        }

        private void Face(Vector3 point)
        {
            Vector3 look = point - Body.transform.position;
            look.y = 0f;
            Body.transform.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
        }
    }
}
