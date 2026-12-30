using System.Collections;
using SS3D.Systems.Selection;
using SS3D.Rendering.URP;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Evacuation;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Data.Persistence;
using SS3D.Systems.Persistence;
using SS3D.Systems.Rounds;
using SS3D.Systems.Shuttles;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.SpawnPoints;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>An evacuation from the call to CentCom, with the shipped shuttle at an airlock in the test room's west wall.</summary>
    // Guards: a called shuttle clears a wall, a body and loose furniture from its dock and docks when the countdown ends, its hatch
    // opens for ordinary crew onto ordinary air, it leaves with a breach, charges and jumps, which throws whoever stands, whoever stood in the hatch is taken along and whoever
    // stayed isn't, and its arrival ends the round with the seated player escaped; a locker in the hatch doesn't hold it open, and
    // whoever it takes in from the airlock is a passenger; without a dock floor nobody boards before the countdown ends; the
    // console refuses whoever has no Command ID or is out of reach, and its loss calls the shuttle · Not cheaper because: it needs a flying grid,
    // live atmos, doors and spawned bodies
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Evacuation)]
    public class EvacuationScenarios : ScenarioFixture
    {
        /// <summary>The middle window of the room's west wall, which becomes the airlock.</summary>
        private static readonly Vector3 DockTile = new(-3f, 0f, -1f);

        /// <summary>A window of the shuttle, on its own map.</summary>
        private static readonly Vector3 HullWindow = new(0f, 0f, 8f);

        private const int OxygenGearInLocker = 8;

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        private static EvacuationSubSystem Evacuation => SubSystems.Get<EvacuationSubSystem>();

        private static ShuttleGrid Grid => Evacuation.ServerGrid;

        private static ShuttleDrive Drive => Grid.GetComponent<ShuttleDrive>();

        [UnityTest]
        public IEnumerator CalledShuttle_Docks_TakesWhoeverIsAboard_AndEndsTheRound()
        {
            ChangesRoom = true;
            RoundSubSystem rounds = SubSystems.Get<RoundSubSystem>();
            Assert.IsTrue(Tiles.TryGetMap(TileMapRegistry.StationId, out TileMap station));
            EntityInvincibility.SetServerBody(Body.NetworkObject, true);
            Assert.AreEqual(EvacRefusal.NoDock, Evacuation.ServerCallRefusal(early: true), "The test room has no dock of its own");

            AirLockOpener airlock = MakeDock(station);

            // In its way: a wall somebody built there, a locker and a person.
            Vector3 walled = DockTile + new Vector3(-4f, 0f, 2f);
            Vector3 stood = DockTile + new Vector3(-3f, 0f, 0f);
            Place(station, "Plenum", walled, Direction.North);
            Place(station, "SteelWall", walled, Direction.North);
            Place(station, "Plenum", stood, Direction.North);
            Place(station, "Plenum", stood + Vector3.left, Direction.North);
            GameObject locker = Place(station, "Locker", stood + Vector3.left, Direction.North);
            Entity bystander = Dummy(stood);
            yield return WaitFor(() => bystander.NetworkObject.IsClientInitialized, "the bystander stands there");

            Assert.AreEqual(EvacRefusal.TooEarly, Evacuation.ServerCallRefusal(), "Nobody but an admin calls it this early");
            yield return Console.Expect("evac call", "Shuttle called");
            Assert.AreEqual(EvacPhase.Called, Evacuation.Phase);
            Assert.IsTrue(rounds.Holds.TimeLimitHeld, "The round timer waits for it");
            yield return Hold(2f);
            Assert.AreEqual(ShuttleDriveState.Hyperspace, Drive.State, "It is still on its way");
            yield return Console.Expect("evac dock", "docks now");
            yield return WaitFor(() => Drive.State == ShuttleDriveState.Thrust, "it comes out of hyperspace", 6f);
            yield return Hold(0.3f);
            EnginesPlayed("HyperspaceEnd");
            yield return WaitFor(() => Evacuation.Phase == EvacPhase.Docked, "the countdown runs out", 12f);
            yield return WaitFor(() => Evacuation.ServerAtDock, "the shuttle is there when it does", 1.5f);
            Assert.AreEqual(ShuttleDriveState.Off, Drive.State);

            Assert.AreEqual(DockPhase.Docked, Grid.ServerDockPhase);
            Assert.IsFalse(TileMapRegistry.HasFloor(station, walled), "What was built in its way is gone");
            Assert.IsFalse(Grid.HasDeckUnder(bystander.transform.position), "The bystander isn't under the hull");
            Assert.Greater(bystander.transform.position.x, DockTile.x, "but inside the airlock");
            Assert.IsTrue(locker != null && locker.transform.position.x > DockTile.x, "and so is the locker");

            Assert.IsTrue(Tiles.TryGetMap(Grid.Id, out TileMap hull));
            Assert.That(PressureAt(Aboard(3, 8)), Is.InRange(95f, 110f), "There is air aboard");
            LockerHoldsItsGear();

            // Boarding, as any of the crew.
            AirLockOpener hatch = Hatch();
            Teleport(Body, DockTile + new Vector3(1f, Body.transform.position.y, 0f));
            Assert.IsTrue(airlock.TryServerOpenFromInteraction(Body.GetComponentInChildren<HumanInventory>()), "The host clicks the station's airlock");
            yield return Hold(1f); // Its leaves slide clear.
            Teleport(Body, DockTile + new Vector3(0f, Body.transform.position.y, 0f));
            yield return WaitFor(() => hatch.IsOpen, "the shuttle's hatch opens as they come up to it");
            Teleport(Body, Shown(2, 9, Body.transform.position.y));
            yield return WaitFor(() => Body.GetComponent<GridRider>().Grid == Grid, "the host is aboard");

            // The gale would throw a sitter out of the chair, so they sit down once it has blown out.
            hull.ClearTileObject(HullWindow, TileLayer.Turf, Direction.North);
            yield return WaitFor(() => PressureAt(Aboard(3, 8)) < 5f, "the shuttle vents through the breach", 40f);
            Teleport(Body, Shown(2, 9, Body.transform.position.y));
            yield return WaitFor(() => !Body.GetComponentInChildren<Ragdoll>().IsKnockedDown, "the host is on their feet", 10f);
            ISeat seat = Object.FindObjectsByType<SeatAnchor>(FindObjectsSortMode.None)
                .First(chair => Vector3.Distance(chair.transform.position, Shown(1, 9, chair.transform.position.y)) < 0.5f);
            Body.GetComponent<HumanoidBodyStateMachine>().ServerTrySit(seat);
            yield return WaitFor(() => seat.Phase == SeatPhase.Seated && seat.Sitter == Body.gameObject, "the host sits down");

            int jumps = 0;
            Drive.Changed += (before, now) => jumps += ShuttleDrive.IsJump(before, now) ? 1 : 0;
            yield return Console.Expect("evac launch", "leaves now");
            yield return WaitFor(() => Evacuation.SecondsLeft <= 1, "it is about to leave", 12f);
            Assert.IsTrue(hatch.ServerDebugHoldOpen(), "The hatch stands open"); // A dummy opens no doors.
            Entity last = Dummy(Shown(3, 13, 0f));
            yield return WaitFor(() => Evacuation.Phase == EvacPhase.InTransit, "it leaves", 5f);
            Assert.IsTrue(rounds.Holds.ArrivalsClosed, "Nobody joins any more");
            yield return WaitFor(() => !hatch.IsOpen && hatch.IsBolted, "the hatch shuts and bolts", 3f);
            Assert.IsTrue(Grid.HasDeckUnder(last.transform.position), "Whoever stood in it is aboard");
            yield return WaitFor(() => Grid.Shown.PointToLocal(last.transform.position).z < 12.6f, "and inside", 1f);

            yield return WaitFor(() => Drive.State == ShuttleDriveState.Charging, "it stops and charges its engines", 10f);
            Vector3 stopped = Grid.Shown.Position;
            Assert.IsFalse(last.GetComponentInChildren<Ragdoll>().IsKnockedDown, "Backing off throws nobody");
            yield return Hold(0.5f);
            EnginesPlayed("HyperspaceBegin");
            ShuttleEngineGlow[] engines = Object.FindObjectsByType<ShuttleEngineGlow>(FindObjectsSortMode.None);
            float charging = engines.Min(engine => engine.Level);
            Assert.That(charging, Is.InRange(0.1f, 0.9f), "Its engines light up");
            yield return WaitFor(() => Drive.State == ShuttleDriveState.Hyperspace, "it jumps", 7f);
            Assert.Less(Vector3.Distance(stopped, Grid.Shown.Position), 0.5f, "from where it charged");
            yield return Hold(0.5f);
            EnginesPlayed("HyperspaceProgress");
            Assert.AreEqual(1f, engines.Min(engine => engine.Level), 0.01f, "Its engines burn in full");
            Assert.Less(Grid.Shown.PointToWorld(Vector3.zero).x, DockTile.x - 100f, "It is gone");
            Assert.IsTrue(last.GetComponentInChildren<Ragdoll>().IsKnockedDown, "The jump throws whoever stands");
            Assert.IsFalse(Body.GetComponentInChildren<Ragdoll>().IsKnockedDown, "but no one in a seat");
            yield return WaitFor(() => !last.GetComponentInChildren<Ragdoll>().IsKnockedDown, "they get up again", 12f);
            Assert.AreSame(Body.gameObject, seat.Sitter, "The host still sits");
            Assert.IsTrue(Grid.HasDeckUnder(Body.transform.position), "aboard");
            foreach (string part in new[] { "FireExtinguisherCabinet", "APC", "ShuttleConsole" })
                Assert.IsTrue(IsUnderCursor(part), $"In flight the cursor still finds the {part}");
            Assert.IsTrue(Grid.HasDeckUnder(last.transform.position), "and so is the last one in");
            Assert.IsFalse(Grid.HasDeckUnder(bystander.transform.position), "The bystander is left behind");
            Assert.Less(PressureAt(Aboard(3, 8)), 5f, "The breach is still open");

            yield return WaitFor(() => Drive.State != ShuttleDriveState.Hyperspace, "it comes out at CentCom", 40f);
            yield return Hold(0.5f);
            Assert.IsTrue(last.GetComponentInChildren<Ragdoll>().IsKnockedDown, "which throws them again");
            Assert.AreSame(Body.gameObject, seat.Sitter);
            Assert.AreEqual(2, jumps, "The host's own view is told of both jumps, once each");
            yield return WaitFor(() => rounds.LastOutcome?.Trigger == RoundEndTrigger.Evacuation, "its arrival ends the round", 60f);
            Assert.AreEqual(EscapeFate.Escaped, rounds.LastOutcome.Players.Single(player => player.Ckey == ServerHelpers.LocalCkey).Fate);
            Assert.AreEqual(RoundWinner.None, rounds.LastOutcome.Winner, "Nobody wins an Extended round");
        }

        [UnityTest]
        public IEnumerator ALockerInTheHatch_GoesInside_AndSoDoesWhoeverStandsBeforeIt()
        {
            ChangesRoom = true;
            Assert.IsTrue(Tiles.TryGetMap(TileMapRegistry.StationId, out TileMap station));
            EntityInvincibility.SetServerBody(Body.NetworkObject, true);
            AirLockOpener airlock = MakeDock(station);
            GameObject locker = Place(station, "Locker", DockTile + new Vector3(3f, 0f, 0f), Direction.North);
            yield return Console.Expect("evac call", "Shuttle called");
            yield return Hold(2f);
            yield return Console.Expect("evac dock", "docks now");
            yield return WaitFor(() => Evacuation.ServerAtDock, "the shuttle docks", 14f);

            AirLockOpener hatch = Hatch();
            Teleport(Body, DockTile + new Vector3(1f, Body.transform.position.y, 0f));
            Assert.IsTrue(airlock.TryServerOpenFromInteraction(Body.GetComponentInChildren<HumanInventory>()));
            yield return Hold(1f);
            Vector3 onTheSill = DockTile + new Vector3(-0.2f, Body.transform.position.y, 0f);
            Teleport(Body, onTheSill);
            yield return WaitFor(() => hatch.IsOpen, "the hatch opens for the host in front of it");
            locker.transform.position = Shown(3, 13, locker.transform.position.y);
            yield return Console.Expect("evac launch", "leaves now");
            yield return WaitFor(() => Evacuation.SecondsLeft <= 1, "it is about to leave", 12f);
            Assert.IsTrue(hatch.IsOpen, "The locker holds the hatch open");
            Assert.IsFalse(Grid.HasDeckUnder(onTheSill), "The host stands on the station's side");
            yield return WaitFor(() =>
            {
                // The locker nudges whoever stands against it.
                if (Evacuation.Phase == EvacPhase.Docked)
                    Teleport(Body, onTheSill);
                return Evacuation.Phase == EvacPhase.InTransit;
            }, "it leaves", 5f);
            yield return WaitFor(() => !hatch.IsOpen && hatch.IsBolted, "the hatch shuts and bolts", 0.5f);
            Assert.IsTrue(Evacuation.ServerIsPassenger(ServerHelpers.LocalCkey), "The host is a passenger, not left behind");
            yield return WaitFor(() => Grid.Shown.PointToLocal(Body.transform.position).z < 12.6f, "and is seen going inside", 1f);
            yield return Hold(0.5f);
            Assert.IsTrue(Grid.HasDeckUnder(Body.transform.position), "The host stays aboard");
            Assert.Less(Grid.Shown.PointToLocal(Body.transform.position).y, 1f, "and wasn't put into the locker, which throws them onto its roof");
            Assert.Less(Grid.Shown.PointToLocal(locker.transform.position).z, 12.6f, "The locker is inside");
            Assert.AreEqual(Grid.Id, locker.GetComponent<PlacedTileObject>().MapId, "and goes along");
        }

        [UnityTest]
        public IEnumerator WithoutADockFloor_NobodyBoardsBeforeTheCountdownEnds()
        {
            ChangesRoom = true;
            Assert.IsTrue(Tiles.TryGetMap(TileMapRegistry.StationId, out TileMap station));
            EntityInvincibility.SetServerBody(Body.NetworkObject, true);
            MakeDock(station);
            yield return Console.Expect("evac call", "Shuttle called");
            yield return Hold(2f);
            station.ClearTileObject(DockTile, TileLayer.Turf, Direction.East);
            station.ClearTileObject(DockTile, TileLayer.Plenum, Direction.North);
            AirLockOpener hatch = Hatch();
            yield return Console.Expect("evac dock", "docks now");
            yield return WaitFor(() => Drive.State == ShuttleDriveState.Off, "it stands at its place", 12f);
            Assert.AreEqual(EvacPhase.Called, Evacuation.Phase, "before the countdown ends");
            Assert.IsTrue(hatch.IsBolted && !Evacuation.ServerAtDock, "Nobody boards while it can be recalled");

            yield return WaitFor(() => Evacuation.ServerAtDock, "it takes people aboard", 8f);
            Assert.AreEqual(EvacPhase.Docked, Evacuation.Phase);
            Assert.IsFalse(hatch.IsBolted);
            int relit = 0;
            Drive.Changed += (_, _) => relit++;
            yield return Hold(2.5f);
            Assert.AreEqual(0, relit, "Its engines stay off while it tries to dock again");
        }

        [UnityTest]
        public IEnumerator TheConsole_AsksForACommandId_AndAHandInReach()
        {
            ChangesRoom = true;
            Assert.IsTrue(Tiles.TryGetMap(TileMapRegistry.StationId, out TileMap station));
            MakeDock(station);
            Vector3 stands = DockTile + new Vector3(3f, 0f, 0f);
            CommsConsoleController console = Place(station, "CommunicationsConsole", stands, Direction.North).GetComponent<CommsConsoleController>();
            yield return WaitFor(() => console.IsPowered, "the console has power");
            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            Vector3 near = stands + new Vector3(0f, Body.transform.position.y, -1f);
            Teleport(Body, near);
            yield return CarryAnId(inventory, AccessMask.None);
            Assert.AreEqual(CommsConsoleController.NeedsCommand, console.ServerAsk(true, Body.Owner));

            yield return CarryAnId(inventory, AccessMask.FromLevels(AccessLevel.Command));
            Assert.AreEqual(EvacText.Refusal(EvacRefusal.TooEarly), console.ServerAsk(true, Body.Owner), "A Command ID may ask");
            Teleport(Body, near + new Vector3(4f, 0f, 0f));
            yield return Hold(0.2f);
            Assert.AreEqual(CommsConsoleController.OutOfReach, console.ServerAsk(true, Body.Owner), "but not from across the room");

            yield return Hold(1.5f);
            Assert.AreEqual(EvacPhase.Idle, Evacuation.Phase, "Nothing is called while it stands");
            // A map load that fits between two round ticks: it says it begins, then takes the console away.
            System.Reflection.FieldInfo beforeRestore = typeof(PersistenceSubSystem).GetField(nameof(PersistenceSubSystem.OnBeforeRestore), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            ((System.Action<PersistenceLayer>)beforeRestore!.GetValue(SubSystems.Get<PersistenceSubSystem>())).Invoke(PersistenceLayer.StationTemplate);
            station.ClearTileObject(stands, TileLayer.FurnitureBase, Direction.North);
            yield return Hold(2.5f);
            Assert.AreEqual(EvacPhase.Idle, Evacuation.Phase, "A map load is no loss");

            Place(station, "CommunicationsConsole", stands, Direction.North);
            yield return Hold(1.5f);
            station.ClearTileObject(stands, TileLayer.FurnitureBase, Direction.North);
            yield return WaitFor(() => Evacuation.Phase == EvacPhase.Called, "the loss of the only console calls the shuttle", 4f);
            Assert.Greater(Evacuation.SecondsLeft, EvacTimes.Arrival, "slower than a crew's call");
            Assert.IsFalse(Evacuation.RecallLocked);
        }

        private IEnumerator CarryAnId(HumanInventory inventory, AccessMask access)
        {
            while (AccessCredentialResolver.TryResolveBoundRecord(inventory, out _, out IDCard old))
                old.Delete();

            yield return null;
            yield return Console.Expect("spawn IDCard hand", "spawned in hand");
            IDCard card = inventory.Hands.SelectedHand.ItemInHand.GetComponent<IDCard>();
            IdAccessSubSystem idAccess = SubSystems.Get<IdAccessSubSystem>();
            idAccess.BindIdCard(card, idAccess.CreateCrewRecord("Scenario", "Captain", Department.Command, access).Id);
        }

        /// <summary>An airlock in the west wall, with the evac dock's marker in it.</summary>
        private static AirLockOpener MakeDock(TileMap station)
        {
            station.ClearTileObject(DockTile, TileLayer.Turf, Direction.North);
            AirLockOpener airlock = Place(station, "ExternalAirlock", DockTile, Direction.East).GetComponent<AirLockOpener>();
            Assert.IsTrue(Tiles.SpawnPoints.TryPlace(SpawnPointRecord.ForEvacDock(DockTile, Direction.West)));
            return airlock;
        }

        private static AirLockOpener Hatch() => Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None)
            .Single(door => door.GetComponent<PlacedTileObject>().MapId == Grid.Id);

        /// <summary>The host's own source for it, which flies along with the shuttle.</summary>
        private static void EnginesPlayed(string clip) =>
            Assert.IsTrue(Grid.GetComponentsInChildren<AudioSource>().Any(source => source.clip != null && source.clip.name == clip), clip + " is heard from the shuttle");

        /// <summary>Whether a cursor straight over that part of the shuttle picks it, far from where it was built.</summary>
        private static bool IsUnderCursor(string asset)
        {
            Selectable part = Object.FindObjectsByType<PlacedTileObject>(FindObjectsSortMode.None)
                .Single(placed => placed.MapId == Grid.Id && placed.tileObjectSO.name == asset).GetComponentInChildren<Selectable>();
            Vector3 middle = part.GetComponentsInChildren<MeshRenderer>().First(mesh => mesh.enabled).bounds.center;
            GameObject eye = new("Cursor over " + asset, typeof(Camera));
            try
            {
                Camera camera = eye.GetComponent<Camera>();
                camera.enabled = false;
                eye.transform.SetPositionAndRotation(middle + (Vector3.up * 10f), Quaternion.LookRotation(Vector3.down, Vector3.forward));
                SelectionPickContext.SetRequest(new SelectionPickContext.Request
                {
                    SourceCamera = camera,
                    ScreenPosition = camera.WorldToScreenPoint(middle),
                    HasScreenPosition = true,
                });
                List<SelectionPickContext.PickDraw> draws = new();
                SelectionPickContext.CollectPickDraws(draws);
                return draws.Any(draw => draw.Color.Equals(part.SelectionColor));
            }
            finally
            {
                SelectionPickContext.ClearRequest();
                Object.DestroyImmediate(eye);
            }
        }

        private static void LockerHoldsItsGear()
        {
            PlacedTileObject locker = Object.FindObjectsByType<PlacedTileObject>(FindObjectsSortMode.None)
                .Single(placed => placed.MapId == Grid.Id && placed.tileObjectSO.name == "LockerOxygen");
            Assert.AreEqual(OxygenGearInLocker, locker.GetComponentsInChildren<AttachedContainer>().Sum(container => container.ItemCount),
                "The locker holds its masks and tanks");
        }

        private static GameObject Place(TileMap map, string asset, Vector3 at, Direction direction)
        {
            Assert.IsTrue(map.PlaceTileObject((TileObjectSo)Tiles.GetAsset(asset), at, direction, true, false, false, out GameObject placed), $"{asset} places");
            return placed;
        }

        private static Entity Dummy(Vector3 at)
        {
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(at, Quaternion.identity);
            EntityInvincibility.SetServerBody(dummy.NetworkObject, true);
            return dummy;
        }

        private static TileCoord Aboard(int x, int z) => new(Grid.Id, x, z);

        /// <summary>Where a tile of the shuttle is now, at height <paramref name="y"/>.</summary>
        private static Vector3 Shown(int x, int z, float y)
        {
            Vector3 world = Grid.Shown.PointToWorld(new Vector3(x, 0f, z));
            return new Vector3(world.x, y, world.z);
        }

        private static float PressureAt(TileCoord tile) =>
            AtmosAreaSampler.TrySampleTile(tile, SubSystems.Get<AtmosSubSystem>().Simulation, out AtmosAreaSample sample)
                ? sample.AveragePressureKpa : 0f;
    }
}
