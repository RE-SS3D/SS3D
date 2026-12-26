using System.Collections;
using System.Linq;
using System.Reflection;
using FishNet;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Assembly;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Combat;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Firefighting;
using SS3D.Systems.Furniture;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Networking;
using SS3D.Systems.Shuttles;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using SS3D.Systems.Vehicles;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a shuttle built of tiles (Documents/plans/shuttle-grids.plan.md, Phase 2): it is drawn into a dock its hull must turn
    // for, a person walks and a locker is dragged through the open hatch, gas passes it, undocking opens both sides to space,
    // in flight body and item keep their place on the deck while a blast opens the hull and nothing on the station, a
    // limp body comes to rest on the moving deck, one thrown off it keeps the speed it had from it, and foam, a spray, a shell casing, a
    // connector port, a generator that blows up and the sweep of loose items know the shuttle's deck from the station's, and a ridden janicart drives aboard, flies along and comes off with its rider · Not cheaper because: the grid's root, tiles, the character controller, the rope, atmos and blasts only meet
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
            // Reached from the deck, but it stands on the station.
            Thing beside = new GameObject(nameof(Thing)).AddComponent<Thing>();
            var across = new InteractionEvent(delayed.Source, beside, click.Point, click.Normal);
            Vector3 stays = across.Point;
            var acrossStep = new LongStep();
            acrossStep.Start(across, default);
            GasAnalyzerSubject scanned = GasAnalyzerSubject.AirAt(Grid.Shown.PointToWorld(Vector3.zero));
            yield return Fly(new Vector3(6f, 0f, -3f), 120f, 4f);
            acrossStep.Update(across, default);
            Assert.AreEqual(1, acrossStep.Asked);
            Assert.AreEqual(stays, across.Point, "A step on what stays behind keeps its place there");
            Object.DestroyImmediate(beside.gameObject);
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
            Assert.That(AirScanApp.ReadAt(Grid.Shown.PointToWorld(Vector3.zero)).Kpa, Is.EqualTo(aboard).Within(1f), "A PDA aboard reads the shuttle's air");
            Assert.That(Kpa(scanned), Is.EqualTo(aboard).Within(1f), "and so does a gas analyzer");
            Assert.That(Vector3.Distance(Vector3.zero, Grid.Shown.PointToLocal(scanned.Position)), Is.LessThan(0.01f), "whose spot goes with the deck");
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

            // Off the deck first: a body and the wrench outlive the shuttle.
            Teleport(Body, new Vector3(0f, Body.transform.position.y, 0f));
            yield return WaitFor(() => Body.GetComponent<GridRider>().Grid == null, "the body is back in the room");
            Grid.ServerDespawn();
            yield return Hold(0.3f);
            Assert.IsTrue(wrench != null, "What lay aboard outlives the shuttle");
        }

        [UnityTest]
        public IEnumerator Aboard_FoamSprayCasingsPortsAndTheSweep_KeepToTheDeck()
        {
            ChangesRoom = true;
            BuildShuttle(Away, 33f);
            yield return Hold(0.5f);

            Assert.AreSame(Grid, HysteresisGridCondition.GridOf(Floor(Hull)), "A tile aboard comes and goes with the grid");
            Assert.IsNull(HysteresisGridCondition.GridOf(Floor(Tiles.CurrentMap)));

            Assert.IsTrue(CleanerFoam.ServerBurst(Grid.Shown.PointToWorld(new Vector3(0f, 0.5f, 0f)), out float floor, out int mapId,
                out Vector2Int[] tiles, out _, out _));
            Assert.AreEqual(Hull.MapId, mapId, "The foam is on the shuttle");
            Assert.AreEqual(9, tiles.Length, "and fills the room up to its walls");
            GunLitter ashore = Casing(new Vector3(1f, 1f, -1f));
            GunLitter aboard = Casing(Grid.Shown.PointToWorld(new Vector3(1f, 1f, -1f)));
            Item loose = Untracked(Grid.Shown.PointToWorld(new Vector3(-1f, 1f, -1f)));
            Item lost = Untracked(new Vector3(-1f, 1f, 1f));
            yield return Hold(2.5f);
            AssertLies(ashore);
            AssertLies(aboard);

            Vector3 corner = new(1f, 0f, 1f);
            Assert.IsTrue(CleanerFoam.Covers(Height(Grid.Shown.PointToWorld(corner), floor)), "It has run into the corner");
            Vector3 shotAt = new(0f, 1f, 1.5f);
            BulletHoleMark hole = BulletHoleMark.At(Grid.Shown.PointToWorld(shotAt), Vector3.up);
            yield return Fly(new Vector3(3f, 0f, 2f), 25f, 1f);
            Assert.IsTrue(hole.TryPlace(out Vector3 holeAt, out _, out _));
            Assert.Less(Vector3.Distance(holeAt, Grid.Shown.PointToWorld(shotAt)), 0.01f, "A bullet hole told late is still where the hull was hit");
            Assert.AreEqual(Aboard(1, 0), VesselAir.TileFor(Air, Aboard(Wall, 0), Grid.Shown.PointToWorld(new Vector3(1.6f, 0.5f, 0f))),
                "A gas vessel pressed on a wall aboard leaks into the room beside it");
            Assert.IsTrue(CleanerFoam.Covers(Height(Grid.Shown.PointToWorld(corner), floor)), "and goes with the deck");
            AssertLies(aboard);

            UntrackedItemSweep.Run(Hull);
            Assert.IsTrue(loose != null, "The sweep of the station leaves the shuttle's items");
            Assert.IsTrue(lost == null, "and takes the station's");

            Item bottle = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.FireExtinguisher, Grid.Shown.PointToWorld(new Vector3(-1f, 1f, 0f)), Quaternion.identity);
            Air.SetTemperature(Aboard(1, 0), 400f);
            Air.SetTemperature(Station(1, 0), 400f);
            typeof(FireExtinguisher).GetMethod("ServerDouse", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(bottle.GetComponent<FireExtinguisher>(),
                new object[] { Grid.Shown.PointToWorld(new Vector3(-1f, 1f, 0f)), Grid.Shown.DirectionToWorld(Vector3.right) });
            Assert.That(KelvinAt(Aboard(1, 0)), Is.LessThan(300f), "The spray cools the tile ahead on the turned deck");
            Assert.That(KelvinAt(Station(1, 0)), Is.GreaterThan(390f), "and not the station's of the same coordinates");

            Place("AtmosPipesSurface", -1, 1);
            AtmosSubSystem atmos = SubSystems.Get<AtmosSubSystem>();
            PlacedTileObject pipe = Grid.GetComponentsInChildren<PlacedTileObject>().Single(placed => AtmosPipeConnectivity.IsGasPipeLayer(placed.Layer));
            yield return WaitFor(() => atmos.PipeRegistry.TryFillNetwork(GasPipeSegmentKey.From(pipe), AtmosGasMix.Pure(AtmosConstants.Nitrogen), 300f),
                "the pipe has a line", 3f);
            Assert.That(Kpa(GasAnalyzerSubject.Of(pipe.GetComponentInChildren<IInteractionTarget>())), Is.EqualTo(300f).Within(3f),
                "A gas analyzer finds the line of a pipe aboard");

            // Dragged aboard, a canister is the station's still, but fastens to the port under it.
            Place("AtmosConnectorPort", 0, 0);
            Tiles.CurrentMap.PlaceTileObject((TileObjectSo)Tiles.GetAsset("CanisterNitrogen"), new Vector3(1f, 0f, 1f), Direction.North, true, false,
                false, out GameObject canister);
            CanisterPortFastener fastener = canister.GetComponent<CanisterPortFastener>();
            yield return Hold(0.3f);
            canister.transform.position = Grid.Shown.PointToWorld(Vector3.zero);
            fastener.RestoreSetup("{\"fastened\":true}");
            Assert.IsTrue(fastener.Fastened, "It fastens to the shuttle's port");
            fastener.RestoreSetup("{\"fastened\":false}");

            Thing part = new GameObject(nameof(Thing)).AddComponent<Thing>();
            part.transform.SetParent(Floor(Hull).transform);
            var reach = new InteractionEvent(Body.GetComponentInChildren<Hands>().SelectedHand, part, Grid.Shown.PointToWorld(Vector3.up), Vector3.up);
            var step = new LongStep();
            step.Start(reach, default);
            yield return null;
            step.Update(reach, default);
            Assert.AreEqual(1, step.Asked, "The step is under way");
            Grid.ServerDespawn();
            yield return Hold(0.3f);
            step.Update(reach, default);
            Assert.AreEqual(1, step.Asked, "A step whose ground is gone ends");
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
            Item wrench = SubSystems.Get<ItemSubSystem>().SpawnItem(Wrench, Grid.Shown.PointToWorld(new Vector3(-1f, 1f, 1f)), Quaternion.identity);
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

                Rigidbody loose = wrench.GetComponent<Rigidbody>();
                Grid.ServerDespawn();
                Assert.IsNull(loose.GetComponentInParent<ShuttleGrid>(), "The shuttle lets the wrench go");
                yield return Hold(0.1f);
                Assert.That(loose.linearVelocity.z, Is.EqualTo(Speed).Within(1f), "When the shuttle goes, what lay aboard keeps its speed too");
            }
            finally
            {
                InstanceFinder.TimeManager.OnTick -= Step;
            }
        }

        [UnityTest]
        public IEnumerator Aboard_AGeneratorBlowsUp_WhereItStands()
        {
            ChangesRoom = true;
            EntityInvincibility.SetServerBody(Body.NetworkObject, true);
            BuildShuttle(Away, 33f);
            Assert.IsFalse(Damaged(Aboard(Wall, 0)));
            Place(AssemblyNames.PacManGenerator, 0, 0);
            Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject((TileObjectSo)Tiles.GetAsset(AssemblyNames.PacManGenerator), Vector3.zero, Direction.North,
                true, false, false, out GameObject ashore));
            FuelPowerGenerator aboard = Grid.GetComponentInChildren<FuelPowerGenerator>();
            yield return Hold(0.5f);

            typeof(FuelPowerGenerator).GetMethod("BlowUp", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(aboard, null);
            SubSystems.Get<StructuralDamageSubSystem>().FlushBlastDemolition();
            yield return WaitFor(() => aboard == null, "nothing is left of it", 3f);
            Assert.IsTrue(Damaged(Aboard(Wall, 0)), "Its blast strikes the shuttle's wall");
            Assert.IsTrue(ashore != null, "The generator on the station's tile of the same coordinates stays");
            Assert.IsFalse(Damaged(Station(0, 0)), "and isn't hurt");
        }

        [UnityTest]
        public IEnumerator Aboard_AJanicartDrives_FliesAlong_AndComesOffWithItsRider()
        {
            ChangesRoom = true;
            EntityInvincibility.SetServerBody(Body.NetworkObject, true);
            BuildShuttle(Away, 30f);
            Assert.IsTrue(Hull.PlaceTileObject((TileObjectSo)Tiles.GetAsset("Janicart"), Vector3.zero, Direction.East, true, false, false, out GameObject placed));
            RiddenVehicle cart = placed.GetComponent<RiddenVehicle>();
            EmptyHands(Body);
            Item key = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.JanicartKey, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(Body.GetComponent<Hands>().SelectedHand.Container.AddItem(key));
            cart.GetComponent<VehicleIgnition>().ServerInsert(key, null);
            Teleport(Body, Grid.Shown.PointToWorld(new Vector3(-1f, Body.transform.position.y, 0f)));
            yield return WaitFor(() => Body.GetComponent<GridRider>().Grid == Grid, "the body is aboard");
            Body.GetComponent<HumanoidBodyStateMachine>().ServerTrySit(cart);
            yield return WaitFor(() => cart.Phase == SeatPhase.Seated && cart.Sitter == Body.gameObject, "the body gets on");
            Vector3 At() => Grid.Shown.PointToLocal(cart.transform.position);
            float Heading() => Mathf.DeltaAngle(Grid.Shown.Yaw, cart.transform.eulerAngles.y);
            Vector3 start = At();

            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>("ShuttleScenarioKeyboard");
            try
            {
                // The key nearest to the hull's own right, so it meets the wall at a slant.
                float wanted = Mathf.Repeat(Grid.Shown.Yaw + 90f - Camera.main.transform.eulerAngles.y, 360f);
                Key way = new[] { Key.W, Key.D, Key.S, Key.A }[Mathf.RoundToInt(wanted / 90f) % 4];
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(way));
                yield return Hold(2f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return Hold(0.6f);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
            }

            Vector3 parked = At();
            float heading = Heading();
            Assert.Greater(parked.x - start.x, 0.2f, "It drives across the deck");
            Assert.AreEqual(0, cart.Room.Blocked(cart.transform.position, cart.transform.eulerAngles.y), "and stops clear of the hull");
            Assert.IsTrue(cart.transform.IsChildOf(Grid.transform), "It hangs under the shuttle");

            yield return Fly(new Vector3(4f, 0f, -2f), 100f, 3f);
            Assert.Less(Vector3.Distance(parked, At()), 0.05f, "Ridden, it keeps its place on the deck");
            Assert.Less(Mathf.Abs(Mathf.DeltaAngle(heading, Heading())), 1f, "and its heading");
            Assert.AreEqual(SeatPhase.Seated, cart.Phase);

            BodyMover.ServerTeleport(Body.gameObject, new Vector3(0f, Body.transform.position.y, -1f), Quaternion.LookRotation(Vector3.right));
            yield return WaitFor(() => Body.GetComponent<GridRider>().Grid == null, "the rider is back in the room");
            yield return Hold(0.3f);
            Assert.Less(Vector3.Distance(new Vector3(0f, cart.transform.position.y, -1f), cart.transform.position), 0.1f, "The cart came with them");
            Assert.IsFalse(cart.transform.IsChildOf(Grid.transform), "and hangs under the station again");
        }

        private static bool Damaged(TileCoord tile) =>
            !SubSystems.Get<StructuralDamageSubSystem>().Service.TryGetIntegrity(tile, out _, out float left, out float max) || left < max;

        private static float Kpa(GasAnalyzerSubject subject)
        {
            GasAnalyzerInterfaceSnapshot reading = default;
            subject.Read(ref reading);
            return reading.Reading.PressureKpa;
        }

        private static NetworkObject Floor(TileMap map)
        {
            Assert.IsTrue(map.TryGetTileLocation(TileLayer.Plenum, Vector3.zero, out ITileLocation location));
            Assert.IsTrue(location.TryGetPlacedObject(out PlacedTileObject placed));
            return placed.NetworkObject;
        }

        /// <summary>A wrench no map knows of, as a gibbed body's parts are.</summary>
        private static Item Untracked(Vector3 at)
        {
            Item item = Object.Instantiate(Assets.Get<Item>(AssetDatabases.Items, Wrench), at, Quaternion.identity);
            InstanceFinder.ServerManager.Spawn(item.gameObject);
            Assert.IsNull(item.GetComponent<PlacedItemObject>());
            return item;
        }

        private static Vector3 Height(Vector3 point, float y) => new(point.x, y, point.z);

        private static float KelvinAt(TileCoord tile) => Air.TryGetCellTemperature(tile, out float kelvin) ? kelvin : 0f;

        /// <summary>A flat piece two centimetres thick, dropped at <paramref name="at"/>.</summary>
        private static GunLitter Casing(Vector3 at)
        {
            GameObject piece = new(nameof(Casing));
            GameObject shape = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(shape.GetComponent<Collider>());
            shape.transform.SetParent(piece.transform);
            shape.transform.localScale = new Vector3(0.06f, 0.02f, 0.04f);
            piece.transform.position = at;
            GunLitter litter = piece.AddComponent<GunLitter>();
            GunLitter.Launch(litter, Vector3.down);
            return litter;
        }

        private static void AssertLies(GunLitter piece)
        {
            Vector3 middle = piece.transform.position;
            Assert.IsTrue(Physics.Raycast(middle + (0.1f * Vector3.up), Vector3.down, out RaycastHit under, 1f, LayerMask.GetMask("Default")));
            Assert.That(under.distance - 0.1f, Is.EqualTo(0.01f).Within(0.004f), "The casing lies on the floor");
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

        private sealed class Thing : MonoBehaviour, IInteractionTarget, IGameObjectProvider
        {
            public GameObject GameObject => gameObject;

            public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => System.Array.Empty<IInteraction>();
        }

        /// <summary>A step that is still under way when the flight is over.</summary>
        private sealed class LongStep : DelayedInteraction
        {
            public LongStep() => Delay = 600f;

            /// <summary>How often it looked whether it may go on, which it doesn't once it is cancelled.</summary>
            public int Asked { get; private set; }

            protected override bool CancelOnMove => false;

            public override string GetName(InteractionEvent interactionEvent) => nameof(LongStep);

            public override bool CanInteract(InteractionEvent interactionEvent) => ++Asked > 0;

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
