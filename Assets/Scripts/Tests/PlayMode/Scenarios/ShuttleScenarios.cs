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
using SS3D.Systems.Inventory.Containers;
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
    // in flight body and item keep their place on the deck while a blast opens the hull and nothing on the station, a
    // limp body comes to rest on the moving deck, and one thrown off it keeps the speed it had from it · Not cheaper because: the grid's root, tiles, the character controller, the rope, atmos and blasts only meet
    // on a live host
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Shuttles)]
    public class ShuttleScenarios : ShuttleFixture
    {
        private const string Wrench = "772da386eb7b01745913050fee544c32";

        /// <summary>Open space, far from the room.</summary>
        private static readonly Vector3 Away = new(40f, 0f, 40f);

        /// <summary>The middle window of the room's west wall.</summary>
        private static readonly Vector3 DockTile = new(-3f, 0f, -1f);

        /// <summary>The middle of the hull's south wall, on its own map.</summary>
        private static readonly Vector3 HatchTile = new(0f, 0f, -Wall);

        private static AtmosSimulation Air => SubSystems.Get<AtmosSubSystem>().Simulation;

        private TileEdge Hatch => new(TileCoord.At(HatchTile, Hull.MapId), Direction.South);

        private static TileEdge Dock => new(TileCoord.At(DockTile, TileMapRegistry.StationId), Direction.West);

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

            Assert.AreEqual(DockRefusal.None, Grid.ServerDock(Hatch, Dock));
            yield return WaitFor(() => Grid.ServerDockPhase == DockPhase.Docked, "the shuttle docks", 12f);
            Assert.That(Vector3.Distance(Grid.Shown.PointToWorld(HatchTile), DockTile + Vector3.left), Is.LessThan(0.01f), "Hatch against dock");
            Assert.AreEqual(0f, Air.GetMoles(Station(-2, -1), AtmosConstants.Plasma), 0.001f, "Nothing passes the shut hatch");

            Tiles.CurrentMap.PlaceTileObject((TileObjectSo)Tiles.GetAsset("Locker"), new Vector3(0f, 0f, -1f), Direction.North, true, false,
                false, out GameObject locker);
            Tiles.CurrentMap.ClearTileObject(DockTile, TileLayer.Turf, Direction.North);
            Hull.ClearTileObject(HatchTile, TileLayer.Turf, Direction.North);
            yield return WaitFor(() => Air.GetMoles(Station(0, 0), AtmosConstants.Plasma) > 0.1f, "the shuttle's plasma reaches the room", 10f);

            Teleport(Body, new Vector3(-1f, Body.transform.position.y, -1f));
            Face(locker.transform.position);
            yield return Hold(0.3f);
            Assert.IsNull(Body.GetComponent<InteractionController>()
                .RunInteractionForTesting(locker, locker.transform.position, "DragInteraction", IntentType.Help), "An empty hand drags the locker");
            Draggable draggable = locker.GetComponent<Draggable>();
            yield return WaitFor(() => draggable.Dragged, "the drag starts");

            yield return Walk(Grid.Shown.PointToWorld(new Vector3(0f, 0f, 1f)));
            Assert.AreSame(Grid, Body.GetComponent<GridRider>().Grid, "Through the hatch, the body is aboard");
            Assert.That(PressureAt(Station(0, 0)), Is.GreaterThan(80f), "The joined hatch holds the air");
            Body.GetComponent<HumanoidLivingController>().CmdReleaseDrag();
            yield return WaitFor(() => !draggable.Dragged, "the dragger lets go");

            Vector3 lockerAt = Grid.Shown.PointToLocal(locker.transform.position);
            Vector3 bodyAt = Grid.Shown.PointToLocal(Body.transform.position);
            Grid.ServerUndock();
            yield return Fly(new Vector3(-2f, 0f, 0.5f), 15f, 3f);
            Assert.That(Vector3.Distance(lockerAt, Grid.Shown.PointToLocal(locker.transform.position)), Is.LessThan(0.02f), "The locker flies along");
            Assert.That(Vector3.Distance(bodyAt, Grid.Shown.PointToLocal(Body.transform.position)), Is.LessThan(0.3f), "and so does the body");

            // Furniture keeps the tile it was built on until it is bolted down again.
            PlacedTileObject placed = locker.GetComponent<PlacedTileObject>();
            Assert.AreSame(Hull, TileMaps.MapUnder(placed), "Loose, it stands on the shuttle's floor");
            Assert.IsTrue(TileRelocation.TryRegisterAtWorkCell(Hull, placed, false, locker.transform.position), "It can be secured there");
            Assert.AreEqual(Hull.MapId, placed.MapId, "and then belongs to the shuttle");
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
            Teleport(Body, Grid.Shown.PointToWorld(new Vector3(-1f, Body.transform.position.y, 0f)));
            Item wrench = SubSystems.Get<ItemSubSystem>().SpawnItem(Wrench, Grid.Shown.PointToWorld(new Vector3(1f, 1f, 1f)), Quaternion.identity);
            yield return WaitFor(() => Body.GetComponent<GridRider>().Grid == Grid, "the body is aboard");

            // It falls while the deck is already moving off and turning under it.
            yield return Fly(new Vector3(2f, 0f, 1f), 30f, 1.5f);
            Vector3 wrenchAt = Grid.Shown.PointToLocal(wrench.transform.position);
            Vector3 bodyAt = Grid.Shown.PointToLocal(Body.transform.position);
            Assert.That(new Vector2(wrenchAt.x - 1f, wrenchAt.z - 1f).magnitude, Is.LessThan(0.6f), "The wrench lands on the deck below it");
            var click = new InteractionEvent(null, null, wrench.transform.position, Grid.Shown.DirectionToWorld(Vector3.forward));
            System.Func<bool> landsLater = new GroundedHit(click, ShuttleGrid.Near(click.Point).transform).Following(click, () => true);
            var delayed = new InteractionEvent(Body.GetComponentInChildren<Hands>().SelectedHand, null, click.Point, click.Normal);
            var step = new LongStep();
            step.Start(delayed, default);
            yield return Fly(new Vector3(6f, 0f, -3f), 120f, 4f);
            Assert.IsTrue(landsLater());
            step.Update(delayed, default);
            Assert.That(Vector3.Distance(click.Point, delayed.Point), Is.LessThan(0.01f), "So does one that takes a while");
            Assert.That(Vector3.Distance(click.Normal, delayed.Normal), Is.LessThan(0.01f), "and it turns with the deck too");
            Assert.That(Vector3.Distance(wrenchAt, Grid.Shown.PointToLocal(click.Point)), Is.LessThan(0.01f), "A click that lands later lands on the same spot of the deck");
            Assert.That(Vector3.Distance(Vector3.forward, Grid.Shown.DirectionToLocal(click.Normal)), Is.LessThan(0.01f), "and faces the same way");
            Assert.That(Vector3.Distance(wrenchAt, Grid.Shown.PointToLocal(wrench.transform.position)), Is.LessThan(0.05f), "It lies still on the deck");
            Assert.That(Vector3.Distance(bodyAt, Grid.Shown.PointToLocal(Body.transform.position)), Is.LessThan(0.3f), "The body stands still on the deck");

            float station = PressureAt(Station(0, 0));
            float aboard = PressureAt(Aboard(0, 0));
            Assert.That(aboard, Is.GreaterThan(20f), "The hull holds air in flight");
            var damage = SubSystems.Get<StructuralDamageSubSystem>();
            for (int i = 0; i < 2; i++)
            {
                damage.ResolveBlast(Aboard(0, 0), 150f, 60f);
                damage.FlushBlastDemolition();
            }

            Assert.IsFalse(TileMapRegistry.HasFloor(Hull, Vector3.zero), "The charge opens the hull");
            Assert.IsTrue(TileMapRegistry.HasFloor(Tiles.CurrentMap, Vector3.zero), "The station's tile of the same coordinates stays");
            yield return WaitFor(() => PressureAt(Aboard(1, 1)) < aboard * 0.5f, "the shuttle vents", 10f);
            Assert.That(PressureAt(Station(0, 0)), Is.EqualTo(station).Within(2f), "The station's air stays");
        }

        [UnityTest]
        public IEnumerator InFlight_ALimpBodyComesToRest_AndStaysWhereItLies()
        {
            EntityInvincibility.SetServerBody(Body.NetworkObject, true);
            BuildShuttle(Away, 0f);
            yield return Hold(0.5f);
            Teleport(Body, Grid.Shown.PointToWorld(new Vector3(0f, Body.transform.position.y, 0f)));
            yield return WaitFor(() => Body.GetComponent<GridRider>().Grid == Grid, "the body is aboard");

            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            ragdoll.ServerKnockdown(60f);
            yield return Fly(new Vector3(6f, 0f, -3f), 30f, 9f);
            Assert.IsTrue(ragdoll.IsResting, "It comes to rest while the deck moves and turns");
            Transform hips = Body.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Hips);
            Vector3 lies = Grid.Shown.PointToLocal(hips.position);
            yield return Fly(new Vector3(-6f, 0f, 3f), -30f, 2f);
            Assert.That(Vector3.Distance(lies, Grid.Shown.PointToLocal(hips.position)), Is.LessThan(0.01f), "It stays where it lies");
        }

        [UnityTest]
        public IEnumerator InFlight_ALimpBodyThrownOffTheDeck_KeepsTheShuttlesSpeed()
        {
            const float Speed = 3f;
            EntityInvincibility.SetServerBody(Body.NetworkObject, true);
            BuildShuttle(Away, 0f);
            Hull.ClearTileObject(new Vector3(Wall, 0f, 0f), TileLayer.Turf, Direction.North);
            yield return WaitFor(() => PressureAt(Aboard(0, 0)) < 1f, "the open hull vents, so no wind pushes", 20f);
            Teleport(Body, Grid.Shown.PointToWorld(new Vector3(0f, Body.transform.position.y, 0f)));
            GridRider rider = Body.GetComponent<GridRider>();
            yield return WaitFor(() => rider.Grid == Grid, "the body is aboard");

            GridFrame from = Grid.Shown;
            uint start = InstanceFinder.TimeManager.Tick;
            void Step() => Grid.ServerSetFrame(from.Position
                + (Speed * (float)InstanceFinder.TimeManager.TicksToTime(InstanceFinder.TimeManager.Tick - start) * Vector3.forward), from.Yaw);
            InstanceFinder.TimeManager.OnTick += Step;
            try
            {
                yield return Hold(1f);
                Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
                ragdoll.ServerKnockdown(20f);
                yield return WaitFor(() => ragdoll.IsRagdollPhase, "the body goes limp");
                ragdoll.ServerApplyBlast(8f * Vector3.right, true);
                yield return WaitFor(() => rider.Grid == null, "it flies out through the gap and leaves the shuttle's frame", 10f);
                yield return Hold(0.3f);
                Vector3 velocity = Body.GetComponentInChildren<RagdollPart>().GetComponent<Rigidbody>().linearVelocity;
                Assert.That(velocity.z, Is.EqualTo(Speed).Within(1f), $"Off the deck it drifts on beside the shuttle ({velocity})");
            }
            finally
            {
                InstanceFinder.TimeManager.OnTick -= Step;
            }
        }

        private static TileCoord Station(int x, int z) => new(TileMapRegistry.StationId, x, z);

        /// <summary>The hatch before there is a shuttle: only its place on the hull matters for the fit.</summary>
        private static TileEdge Hatch0() => new(TileCoord.At(HatchTile, TileMapRegistry.StationId), Direction.South);

        private static float PressureAt(TileCoord tile) =>
            AtmosAreaSampler.TrySampleTile(tile, Air, out AtmosAreaSample sample) ? sample.AveragePressureKpa : 0f;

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

        /// <summary>A step that is still under way when the flight is over.</summary>
        private sealed class LongStep : DelayedInteraction
        {
            public LongStep() => Delay = 600f;

            protected override bool CancelOnMove => false;

            public override string GetName(InteractionEvent interactionEvent) => nameof(LongStep);

            public override bool CanInteract(InteractionEvent interactionEvent) => true;

            public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference)
            {
            }

            protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
            {
            }
        }

        private void Face(Vector3 point)
        {
            Vector3 look = point - Body.transform.position;
            look.y = 0f;
            Body.transform.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
        }
    }
}
