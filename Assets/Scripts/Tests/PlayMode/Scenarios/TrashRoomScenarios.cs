using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Systems.Assembly;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Furniture.TrashRoom;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Npc;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using SS3D.Systems.Vehicles;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: the trash room of the disposals test station works end to end (design disposal.md "The trash room") · Not cheaper because: belts, recycler, stacker and blast doors meet only in physics, power and the atmos of a loaded map
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Disposal)]
    public class TrashRoomScenarios : ScenarioFixture
    {
        private const float RoomPressure = 80f;

        protected override string StationFixture => "Builds/Game/Data/StationTemplates/disposaltest.json";

        protected override bool ChecksRoomAir => false;

        [UnityTest]
        public IEnumerator Scrap_IsRecycledAndStacked_AndTheStackGoesDownTheChute()
        {
            ChangesRoom = true;
            StackingMachine stacker = Only<StackingMachine>();
            yield return WaitFor(() => stacker.IsPowered && Only<Recycler>().IsRunning, "the machines have power", 20f);
            Lever.ServerSet(1);
            yield return WaitFor(() => Belts.All(belt => belt.Run == 1), "every belt of the lever runs", 3f);

            for (int i = 0; i < 4; i++)
            {
                AssemblyItemSpawner.SpawnDropped("SteelSheet", 1, At(1, 5) + (Vector3.up * 0.4f), 0f, isLogged: false, snapToSurface: false);
                yield return Hold(0.4f);
            }

            yield return WaitFor(() => Held("Steel sheet") == 2, "four steel in, two out of the recycler and off the bend into the stacker", 15f);
            Only<StackingConsole>().ServerPanelAction(0);
            Assert.AreEqual(0, Held("Steel sheet"));
            Vector3 hall = At(7, 0);
            yield return WaitFor(() => Object.FindObjectsByType<Item>(FindObjectsSortMode.None).Any(item => item.name.StartsWith("SteelSheet")
                && item.StackCount == 2 && Vector3.Distance(item.transform.position, hall) < 4f), "the pair comes out in the hall", 20f);

            Lever.ServerSet(0);
            yield return WaitFor(() => Belts.All(belt => belt.Run == 0), "the lever stops them", 3f);
        }

        [UnityTest]
        public IEnumerator ABodyRidesTheBelt()
        {
            ChangesRoom = true;
            yield return WaitFor(() => Only<StackingMachine>().IsPowered, "there is power", 20f);
            Teleport(Body, At(3, 4) + (Vector3.up * ConveyorBelt.Top));
            yield return Hold(0.5f);
            Lever.ServerSet(1);
            yield return WaitFor(() => Vector3.Distance(Body.transform.position, At(0, 2)) < 0.8f, "it is carried round the bend, standing", 8f);
            Lever.ServerSet(0);
        }

        [UnityTest]
        public IEnumerator ACrateRidesRoundTheBendOntoTheDriver_AndIsThrownOut()
        {
            ChangesRoom = true;
            yield return WaitFor(() => Only<StackingMachine>().IsPowered, "there is power", 20f);
            Draggable crate = Object.FindObjectsByType<Draggable>(FindObjectsSortMode.None)
                .Where(piece => piece.name.StartsWith("SupplyCrate")).OrderBy(piece => Vector3.Distance(piece.transform.position, At(4, 7))).First();
            crate.transform.position = At(3, 4);

            Lever.ServerSet(1);
            yield return WaitFor(() => Vector3.Distance(crate.transform.position, At(0, 0)) < 0.35f, "it reaches the driver", 12f);
            Lever.ServerSet(0);
            yield return Hold(1f);
            Press(Only<LaunchConsole>(), "Launch");
            yield return WaitFor(() =>
            {
                // A canister with a hole in it: the jet doesn't take the throw away.
                if (crate != null)
                {
                    crate.ServerSetJet(Vector3.right * 0.3f);
                }

                return crate == null || crate.transform.position.x < At(-3, 0).x;
            }, "it flies out", 6f);
        }

        [UnityTest]
        public IEnumerator TheLaunchConsole_IsWorkedOnlyInReach_AndCountingDownTakesOnlyStop()
        {
            ChangesRoom = true;
            LaunchConsole console = Only<LaunchConsole>();
            BlastDoor door = DoorOf(3);
            yield return WaitFor(() => Only<StackingMachine>().IsPowered, "there is power", 20f);
            yield return Open(console);
            MachinePanelInterfaceController window = console.GetComponent<MachinePanelInterfaceController>();
            void Click(string label) => window.CmdSetActionControl(MachineInterfaceControlIds.Panel.Press, ActionOf(console, label));

            int launch = ActionOf(console, "Launch");
            Click("Start");
            yield return Hold(0.3f);
            Assert.AreEqual(new[] { "Stop" }, ButtonsOf(console).Select(button => button.Text).ToArray(), "as in /tg/");
            window.CmdSetActionControl(MachineInterfaceControlIds.Panel.Press, launch);
            yield return Hold(1.5f);
            Assert.IsFalse(door.IsOpen, "a launch now is refused while it counts");
            Click("Stop");
            yield return Hold(0.3f);
            Assert.Greater(ButtonsOf(console).Length, 1);

            Vector3 at = Body.transform.position;
            Teleport(Body, At(7, 0));
            Click("Launch");
            yield return Hold(1.5f);
            Assert.IsFalse(door.IsOpen, "nobody presses it from the hall");
            Teleport(Body, at);
            Click("Launch");
            yield return Hold(1.5f);
            Assert.IsFalse(door.IsOpen, "the window shut when they left");
            yield return Open(console);
            Click("Launch");
            yield return WaitFor(() => door.IsOpen, "back at it, it launches", 3f);
        }

        [UnityTest]
        public IEnumerator ALaunchIsOneForAllItsControls_AndOutlivesThem()
        {
            ChangesRoom = true;
            BlastDoor door = DoorOf(3);
            LaunchConsole console = Only<LaunchConsole>();
            DoorButton button = Only<DoorButton>();
            ((IPersistentSetup)button.GetComponent<MachineLink>()).RestoreSetup("{\"id\":3}");
            yield return WaitFor(() => Only<StackingMachine>().IsPowered, "there is power", 20f);

            Press(console, "Launch");
            yield return WaitFor(() => door.IsOpen, "the blast door opens", 3f);
            console.NetworkObject.Despawn();
            yield return Hold(6f);
            Assert.IsTrue(door.IsOpen, "still open, about to shut");
            Item load = AssemblyItemSpawner.SpawnDropped("SteelSheet", 1, At(0, 0) + (Vector3.up * 0.5f), 0f, isLogged: false, snapToSurface: false);
            button.ServerPress();
            yield return WaitFor(() => !door.IsOpen, "it shuts though the console that opened it is gone", 3f);
            yield return Hold(1.5f);
            Assert.Less(Vector3.Distance(load.transform.position, At(0, 0)), 0.6f, "the button didn't fire the driver at the shut door");
        }

        [UnityTest]
        public IEnumerator SomebodyComesOutOfThePipes_ThoughACrateStandsOnTheBelt()
        {
            ChangesRoom = true;
            Draggable crate = Object.FindObjectsByType<Draggable>(FindObjectsSortMode.None).First(piece => piece.name.StartsWith("SupplyCrate"));
            crate.transform.position = At(1, 5);
            DisposalOutlet outlet = Object.FindObjectsByType<DisposalOutlet>(FindObjectsSortMode.None)
                .OrderBy(each => Vector3.Distance(each.transform.position, At(0, 5))).First();
            DisposalUnit unit = Object.FindObjectsByType<DisposalUnit>(FindObjectsSortMode.None).Where(each => !each.IsChute)
                .OrderBy(each => Vector3.Distance(each.transform.position, outlet.transform.position)).First();
            Teleport(Body, unit.transform.position + Vector3.right);
            yield return WaitFor(() => unit.Full, "the unit by the door is ready", 40f);
            Assert.IsTrue(unit.ServerTryTakeIn(Body.gameObject));
            unit.ServerSetHandle(true, null);
            yield return WaitFor(() => !unit.Holds(Body.gameObject), "it flushes", 8f);
            yield return WaitFor(() => StowRegistry.IsInPipe(Body.gameObject), "they are in the pipes", 3f);
            Assert.IsEmpty(BodiesAt(Body.transform.position), "no door or machine over the pipe takes them for somebody in it");
            yield return WaitFor(() => !StowRegistry.IsStowed(Body.gameObject), "the outlet lets them out", 9f);
            Assert.Less(Vector3.Distance(Body.transform.position, outlet.transform.position), 4f, "that outlet");
            Assert.IsNotEmpty(BodiesAt(Body.transform.position));
        }

        [UnityTest]
        public IEnumerator SomebodyFromThePipes_LandsOnTheBeltInFront_ThoughItStandsStill([Values(false, true)] bool unconscious)
        {
            ChangesRoom = true;
            DisposalOutlet outlet = Object.FindObjectsByType<DisposalOutlet>(FindObjectsSortMode.None)
                .OrderBy(each => Vector3.Distance(each.transform.position, At(0, 5))).First();
            if (unconscious)
            {
                Body.GetComponent<Ragdoll>().ServerKnockdown(30f);
            }

            Assert.IsTrue(SubSystems.Get<DisposalSubSystem>().ServerStow(Body.gameObject, Object.FindFirstObjectByType<DisposalUnit>()));
            outlet.OnFlushArrived(System.Array.Empty<Item>(), new[] { Body.gameObject }, null);
            yield return WaitFor(() => !StowRegistry.IsStowed(Body.gameObject), "the outlet lets them out", 9f);
            yield return Hold(2f);
            Vector3 off = Body.transform.position - outlet.FeedsAt;
            Assert.Less(Mathf.Max(Mathf.Abs(off.x), Mathf.Abs(off.z)), 0.5f, $"on the first belt, not {off} from its middle");
            Assert.Greater(Body.transform.position.y, outlet.transform.position.y + ConveyorBelt.Top - 0.05f, "and on top of it");
        }

        [UnityTest]
        public IEnumerator WhatIsTakenOutOfABoxOnABelt_IsOnItsOwn()
        {
            ChangesRoom = true;
            yield return WaitFor(() => Only<StackingMachine>().IsPowered, "there is power", 20f);
            Item box = AssemblyItemSpawner.SpawnDropped("ToolboxBlue", 1, At(4, 4) + (Vector3.up * 0.4f), 0f, isLogged: false, snapToSurface: false);
            Item wrench = SubSystems.Get<ItemSubSystem>().SpawnItemAtRest(Items.Wrench, At(6, 5), 0f);
            yield return null;
            AttachedContainer inside = box.GetComponentInChildren<AttachedContainer>(true);
            Assert.IsTrue(inside.AddItem(wrench), "the wrench goes in the box");
            Lever.ServerSet(1);
            yield return WaitFor(() => box.TryGetComponent(out Rigidbody body) && body.excludeLayers == ~0, "the box rides", 3f);

            Vector3 floor = At(6, 5);
            Assert.IsTrue(ItemLifecycle.ServerReleaseToWorld(wrench, floor + Vector3.up, Quaternion.identity, onSurface: false));
            Assert.AreEqual(0, wrench.GetComponent<Rigidbody>().excludeLayers.value, "it touches things");
            yield return WaitFor(() => wrench.transform.position.y < floor.y + 0.2f, "it falls", 3f);
            yield return Hold(1f);
            Assert.Less(Vector2.Distance(new Vector2(wrench.transform.position.x, wrench.transform.position.z), new Vector2(floor.x, floor.z)), 0.4f,
                "and doesn't go along with the box");
        }

        [UnityTest]
        public IEnumerator ALaunch_ShutsADoorRenumberedMeanwhile_AndIsntSavedAsStartingOpen()
        {
            ChangesRoom = true;
            BlastDoor door = DoorOf(3);
            BlastDoor inner = DoorOf(4);
            yield return WaitFor(() => Only<StackingMachine>().IsPowered, "there is power", 20f);
            string saved = ((IPersistentSetup)door).CaptureSetup();
            string savedInner = ((IPersistentSetup)inner).CaptureSetup();
            Press(Only<LaunchConsole>(), "Launch");
            yield return WaitFor(() => door.IsOpen && !inner.IsOpen, "the launch has both the other way", 3f);
            Assert.AreEqual(saved, ((IPersistentSetup)door).CaptureSetup());
            Assert.AreEqual(savedInner, ((IPersistentSetup)inner).CaptureSetup());
            ((IPersistentSetup)door.GetComponent<MachineLink>()).RestoreSetup("{\"id\":9}");
            yield return WaitFor(() => !door.IsOpen, "it shuts under its new number", 9f);
        }

        [UnityTest]
        public IEnumerator ACountdownThatLostItsDriver_CanBeStopped_AndOpensNothing()
        {
            ChangesRoom = true;
            BlastDoor door = DoorOf(3);
            LaunchConsole console = Only<LaunchConsole>();
            yield return WaitFor(() => Only<StackingMachine>().IsPowered, "there is power", 20f);
            int sooner = TimerDownOf(console);
            for (int i = 0; i < 5; i++)
            {
                console.ServerPanelAction(sooner);
            }

            int start = ActionOf(console, "Start");
            console.ServerPanelAction(start);
            Only<MassDriver>().NetworkObject.Despawn();
            yield return Hold(0.5f);
            Press(console, "Stop");
            Assert.IsEmpty(ButtonsOf(console), "nothing to work without a driver");
            console.ServerPanelAction(start);
            yield return Hold(6f);
            Assert.IsEmpty(ButtonsOf(console), "the count is over");
            Assert.IsFalse(door.IsOpen, "and no launch came of it");
        }

        [UnityTest]
        public IEnumerator TheConsoleFlipsEachDoor_AndSaysHowTheyStand()
        {
            ChangesRoom = true;
            BlastDoor door = DoorOf(3);
            BlastDoor inner = DoorOf(4);
            ((IPersistentSetup)inner.GetComponent<MachineLink>()).RestoreSetup("{\"id\":3}");
            LaunchConsole console = Only<LaunchConsole>();
            yield return WaitFor(() => Only<StackingMachine>().IsPowered, "there is power", 20f);
            Assert.AreEqual("Some open", DoorsOf(console));
            Press(console, "Toggle");
            Assert.IsTrue(door.IsOpen && !inner.IsOpen, "each the other way, as in /tg/");
            Press(console, "Toggle");
            Assert.IsTrue(!door.IsOpen && inner.IsOpen);
        }

        [UnityTest]
        public IEnumerator ABrokenStacker_LeavesItsSheets_AndTheBeltItFedIsAnEnd()
        {
            ChangesRoom = true;
            StackingMachine stacker = Only<StackingMachine>();
            yield return WaitFor(() => stacker.IsPowered, "there is power", 20f);
            Lever.ServerSet(1);
            AssemblyItemSpawner.SpawnDropped("SteelSheet", 7, At(4, 5) + (Vector3.up * 0.4f), 0f, isLogged: false, snapToSurface: false);
            yield return WaitFor(() => Held("Steel sheet") == 7, "it takes them", 10f);
            ConveyorBelt fed = Belts.OrderBy(belt => Vector3.Distance(belt.transform.position, At(3, 3))).First();
            Assert.IsTrue(fed.Shape.Fed);
            TileCoord tile = TileMaps.TileOf(stacker.transform);
            for (int i = 0; i < 10 && stacker != null; i++)
            {
                SubSystems.Get<StructuralDamageSubSystem>().TryApplyStructuralDamage(tile, 500f, StructuralDamageSource.Console);
                yield return Hold(0.2f);
            }

            Assert.IsTrue(stacker == null, "it is destroyed");
            Assert.IsTrue(Object.FindObjectsByType<Item>(FindObjectsSortMode.None).Any(item => item.name.StartsWith("SteelSheet") && item.StackCount == 7
                && Vector3.Distance(item.transform.position, At(4, 3)) < 2f), "its seven sheets lie there");
            Assert.IsFalse(fed.Shape.Fed, "nothing feeds that belt now");
        }

        [UnityTest]
        public IEnumerator ABrainInABag_StopsTheRecyclerToo()
        {
            ChangesRoom = true;
            Recycler recycler = Only<Recycler>();
            yield return WaitFor(() => recycler.IsRunning, "the recycler has power", 20f);
            // Two tiles before the recycler: on At(2, 5) the toolbox spawns inside the mouth before the brain is added.
            Item bag = AssemblyItemSpawner.SpawnDropped("ToolboxBlue", 1, At(1, 5) + (Vector3.up * 0.4f), 0f, isLogged: false, snapToSurface: false);
            Item brain = SubSystems.Get<ItemSubSystem>().SpawnItemAtRest(Items.HumanBrain, At(6, 5), 0f);
            yield return null;
            Assert.IsTrue(bag.GetComponentInChildren<AttachedContainer>(true).AddItem(brain), "the brain goes in the box");
            Lever.ServerSet(1);
            yield return WaitFor(() => recycler.Halted, "it stops for the brain", 8f);
            yield return Hold(0.5f);
            Assert.IsTrue(bag != null && brain != null, "and neither is ground up");
        }

        [UnityTest]
        public IEnumerator ALineRunBackwards_CarriesTheRecyclersSheetsThroughWhole()
        {
            ChangesRoom = true;
            Recycler recycler = Only<Recycler>();
            yield return WaitFor(() => recycler.IsRunning, "the recycler has power", 20f);
            Item sheets = AssemblyItemSpawner.SpawnDropped("SteelSheet", 20, At(4, 5) + (Vector3.up * 0.4f), 0f, isLogged: false, snapToSurface: false);
            Lever.ServerSet(-1);
            yield return WaitFor(() => sheets == null || sheets.transform.position.x < At(2, 5).x, "they go back past its wheel", 8f);
            Assert.IsTrue(sheets != null && sheets.StackCount == 20, "and it leaves them alone");
            Lever.ServerSet(0);
        }

        /// <summary>One with a player, and one nobody plays.</summary>
        [UnityTest]
        public IEnumerator SomebodyGettingUpOnABelt_GoesOnWithIt([Values(true, false)] bool owned)
        {
            ChangesRoom = true;
            yield return WaitFor(() => Only<StackingMachine>().IsPowered, "there is power", 20f);
            Vector3 start = At(4, 4) + (Vector3.up * ConveyorBelt.Top);
            Entity person = owned ? Body : SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(start, Quaternion.identity);
            Teleport(person, start);
            yield return Hold(0.3f);
            Ragdoll ragdoll = person.GetComponentInChildren<Ragdoll>();
            ragdoll.ServerKnockdown(1f);
            yield return WaitFor(() => ragdoll.IsGettingUp, "they start to get up", 8f);
            foreach (ConveyorBelt belt in Belts)
            {
                belt.ServerSetRun(1, 0.5f);
            }

            float from = person.transform.position.x;
            float since = Time.time;
            yield return WaitFor(() => !ragdoll.IsGettingUp, "they stand", 8f);
            float went = from - person.transform.position.x;
            Debug.Log($"[Trash] got up in {Time.time - since:F2} s, {went:F2} m on, at {person.transform.position - At(0, 0)}");
            Assert.Greater(went, Mathf.Min(3f, (Time.time - since - 0.3f) * 0.5f * ConveyorRules.Speed), "the belt took them along all the while");
            Assert.AreEqual(start.y, person.transform.position.y, 0.1f, "on top of it");
        }

        /// <summary>However they are, one with a player and one nobody plays: a launch takes both along.</summary>
        [UnityTest]
        public IEnumerator PeopleOnTheDriver_AreLaunched([Values("standing", "hurt", "critical", "getting up")] string how)
        {
            ChangesRoom = true;
            yield return WaitFor(() => Only<StackingMachine>().IsPowered, "there is power", 20f);
            Vector3 plate = At(0, 0) + (Vector3.up * ConveyorBelt.Top);
            Entity[] people = { Body, SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(plate + (Vector3.right * 0.2f), Quaternion.identity) };
            Teleport(Body, plate + (Vector3.left * 0.2f));
            yield return Hold(0.3f);
            Ragdoll[] ragdolls = people.Select(person => person.GetComponentInChildren<Ragdoll>()).ToArray();
            foreach (Entity person in people)
            {
                if (how == "hurt")
                {
                    HumanHealthController health = person.GetComponent<HumanHealthController>();
                    health.ApplyDamage(BodyZone.LeftLeg, 80f, 0f, bruteType: BruteType.Blunt);
                    health.ApplyDamage(BodyZone.RightLeg, 80f, 0f, bruteType: BruteType.Blunt);
                }
                else if (how == "critical")
                {
                    MakeCritical(person);
                }
                else if (how == "getting up")
                {
                    person.GetComponentInChildren<Ragdoll>().ServerKnockdown(1f);
                }
            }

            yield return WaitFor(() => ragdolls.All(ragdoll => how switch
            {
                "hurt" => ragdoll.IsDowned && !ragdoll.IsFallingDowned,
                "critical" => ragdoll.IsKnockedDown,
                "getting up" => ragdoll.IsGettingUp,
                _ => true,
            }), "they are " + how, 12f);
            Press(Only<LaunchConsole>(), "Launch");
            foreach (Entity person in people)
            {
                Transform hips = person.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Hips);
                yield return WaitFor(() => hips.position.x < At(-2, 0).x, $"{person.name} is out in space, not at {hips.position - At(0, 0)}", 10f);
            }
        }

        [UnityTest]
        public IEnumerator ASkeletonOnTheDriver_IsLaunched()
        {
            ChangesRoom = true;
            yield return WaitFor(() => Only<StackingMachine>().IsPowered, "there is power", 20f);
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(At(0, 0) + (Vector3.up * ConveyorBelt.Top), Quaternion.identity);
            yield return Hold(0.5f);
            Assert.IsTrue(dummy.TryServerDust(out string refusal), refusal);
            HumanSkeleton skeleton = Only<HumanSkeleton>();
            yield return WaitFor(() => !skeleton.IsStanding, "it drops", 3f);
            yield return Hold(1f);
            Press(Only<LaunchConsole>(), "Launch");
            yield return WaitFor(() => skeleton.Hips.position.x < At(-2, 0).x, $"it is out in space, not at {skeleton.Hips.position - At(0, 0)}", 10f);
        }

        [UnityTest]
        public IEnumerator APieceBoltedDownAsItRollsOffABelt_StaysThere()
        {
            ChangesRoom = true;
            yield return WaitFor(() => Only<StackingMachine>().IsPowered, "there is power", 20f);
            TileSubSystem map = SubSystems.Get<TileSubSystem>();
            Vector3 cell = new(0f, 0f, 0f);
            Assert.IsTrue(FreeTile.TryFindNear(map.CurrentMap, (TileObjectSo)map.GetAsset("LockerMedical"), cell, Direction.North, out cell));
            FloorBolts bolts = map.Construction.TryPlaceTile((TileObjectSo)map.GetAsset("LockerMedical"), cell, Direction.North,
                replaceExisting: false).Instance.GetComponent<FloorBolts>();
            bolts.ServerSetBolted(map.CurrentMap, false);
            // As a slow belt leaves it: half a metre to go, in seconds.
            bolts.GetComponent<Draggable>().ServerCarryAlong(Vector3.right * 0.2f, 2.5f, 30f);
            yield return Hold(0.5f);
            Assert.IsTrue(bolts.ServerSetBolted(map.CurrentMap, true));
            Vector3 stands = bolts.transform.position;
            yield return Hold(1f);
            Assert.Less(Vector3.Distance(stands, bolts.transform.position), 0.001f);
        }

        [UnityTest]
        public IEnumerator ALaunchShutsTheInnerDoorFirst_AndTheRoomKeepsItsAir()
        {
            ChangesRoom = true;
            BlastDoor door = DoorOf(3);
            BlastDoor inner = DoorOf(4);
            AtmosSimulation air = SubSystems.Get<AtmosSubSystem>().Simulation;
            TileCoord room = TileMaps.TileOf(Lever.transform);
            yield return WaitFor(() => air.GetCellPressure(room) > RoomPressure && Only<StackingMachine>().IsPowered, "the room has air and power", 20f);
            float before = air.GetCellPressure(room);

            Item load = AssemblyItemSpawner.SpawnDropped("SteelSheet", 1, At(0, 0) + (Vector3.up * 0.5f), 0f, isLogged: false,
                snapToSurface: false);
            yield return Hold(1f);
            Assert.IsFalse(door.IsOpen);

            Press(Only<LaunchConsole>(), "Launch");
            Assert.IsFalse(inner.IsOpen, "the inner door shuts at once");
            Assert.IsFalse(door.IsOpen, "and the launch door waits for it");
            yield return WaitFor(() => door.IsOpen, "the blast door opens", 2f);
            Assert.IsFalse(inner.IsOpen);
            yield return WaitFor(() => load == null || load.transform.position.x < At(-3, 0).x, "the load is thrown out", 5f);
            yield return WaitFor(() => !door.IsOpen, "the door shuts behind it", 10f);
            Assert.IsFalse(inner.IsOpen, "the inner door stays shut until that one has");
            yield return WaitFor(() => inner.IsOpen, "and then opens again", 3f);
            yield return Hold(2f);
            float after = air.GetCellPressure(room);
            Debug.Log($"[Launch] the room went from {before:F1} to {after:F1} kPa");
            Assert.Greater(after, before * 0.95f, "the room kept its air");
        }

        [UnityTest]
        public IEnumerator WhatTheInnerDoorShutsOn_IsLaunchedNextTime()
        {
            ChangesRoom = true;
            yield return WaitFor(() => Only<StackingMachine>().IsPowered, "there is power", 20f);
            BlastDoor inner = DoorOf(4);
            Draggable crate = Object.FindObjectsByType<Draggable>(FindObjectsSortMode.None)
                .Where(piece => piece.name.StartsWith("SupplyCrate")).OrderBy(piece => Vector3.Distance(piece.transform.position, At(4, 7))).First();
            crate.transform.position = At(0, 3);
            Teleport(Body, At(0, 4) + (Vector3.up * ConveyorBelt.Top));
            Item load = AssemblyItemSpawner.SpawnDropped("SteelSheet", 1, At(0, 2) + (Vector3.up * 0.4f), 0f, isLogged: false,
                snapToSurface: false);
            Transform[] things = { load.transform, crate.transform, Body.transform };
            yield return Hold(0.5f);
            Lever.ServerSet(1);
            bool IsOut(Transform thing) => thing == null || thing.position.x < At(-3, 0).x;

            // Each is caught in the doorway in turn, or was thrown out before it got there.
            foreach (Transform thing in things)
            {
                yield return WaitFor(() => IsOut(thing) || Vector3.Distance(thing.position, At(0, 1)) < 0.5f, $"{thing.name} comes into the doorway", 20f);
                if (IsOut(thing))
                {
                    continue;
                }

                Press(Only<LaunchConsole>(), "Launch");
                Assert.IsFalse(inner.IsOpen);
                yield return Hold(2f);
                Debug.Log($"[Launch] {thing.name} was shut on, now at {thing.position - At(0, 0)}");
                yield return WaitFor(() => inner.IsOpen, "the inner door opens again", 12f);
            }

            yield return Hold(4f);
            Press(Only<LaunchConsole>(), "Launch");
            foreach (Transform thing in things)
            {
                yield return WaitFor(() => IsOut(thing), $"{thing.name} is out, not at {(thing == null ? Vector3.zero : thing.position - At(0, 0))}", 8f);
            }
        }

        [UnityTest]
        public IEnumerator TheVentDoorStartsOpen_AndItsButtonShutsIt()
        {
            ChangesRoom = true;
            BlastDoor vent = DoorOf(4);
            Assert.IsTrue(vent.IsOpen, "the map says it starts open");
            yield return WaitFor(() => Only<StackingMachine>().IsPowered, "there is power", 20f);
            Only<DoorButton>().ServerPress();
            Assert.IsFalse(vent.IsOpen);
            Assert.IsFalse(DoorOf(3).IsOpen, "the other door has another number");
            yield return Hold(1.2f);
            Only<DoorButton>().ServerPress();
            Assert.IsTrue(vent.IsOpen);
        }

        [UnityTest]
        public IEnumerator TheChutesDoorsAreShut_AndOpenForWhatGoesIn()
        {
            ChangesRoom = true;
            DisposalUnit chute = Object.FindObjectsByType<DisposalUnit>(FindObjectsSortMode.None).Where(unit => unit.IsChute)
                .OrderBy(unit => Vector3.Distance(unit.transform.position, At(2, 3))).First();
            Transform[] doors = { chute.transform.Find("DoorLeft"), chute.transform.Find("DoorRight") };
            bool AreShut() => doors.All(door => Quaternion.Angle(Quaternion.identity, door.localRotation) < 5f);
            bool AreOpen() => doors.All(door => Quaternion.Angle(Quaternion.identity, door.localRotation) > 60f);
            yield return Hold(1.5f);
            Assert.IsTrue(AreShut(), "nothing is going in");
            Item sheet = AssemblyItemSpawner.SpawnDropped("SteelSheet", 1, chute.transform.position + (chute.transform.forward * 0.6f) + (Vector3.up * 0.4f),
                0f, isLogged: false, snapToSurface: false);
            yield return null;
            Assert.IsTrue(chute.ServerCatch(sheet));
            yield return WaitFor(AreOpen, "they open for it", 2f);
            yield return WaitFor(AreShut, "they shut behind it", 4f);
        }

        [UnityTest]
        public IEnumerator AnItemStopsAtAGlassPane()
        {
            ChangesRoom = true;
            yield return WaitFor(() => Only<StackingMachine>().IsPowered, "there is power", 20f);
            ConveyorBelt belt = Belts.OrderBy(each => Vector3.Distance(each.transform.position, At(0, 3))).First();
            Vector3 ahead = belt.transform.forward;
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            Vector3 cell = belt.transform.position;
            Assert.IsTrue(tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset(AssemblyNames.GlassPane), new Vector3(cell.x, 0f, cell.z),
                belt.GetComponent<PlacedTileObject>().Direction, replaceExisting: false).Success);
            Item item = AssemblyItemSpawner.SpawnDropped("Crowbar", 1, cell + (Vector3.up * 0.5f), 0f, isLogged: false, snapToSurface: false);
            yield return Hold(0.5f);
            Lever.ServerSet(1);
            yield return Hold(4f);
            float past = Vector3.Dot(item.GetComponent<Rigidbody>().worldCenterOfMass - cell, ahead);
            Assert.That(past, Is.InRange(0f, 0.5f), "it lies against the pane");
        }

        /// <summary>
        /// Somebody a draught slowed has the locker behind up against them, and it pushes them into the glass at the first corner.
        /// </summary>
        [UnityTest]
        public IEnumerator ALocker_PushesNobodyOutThroughTheGlass()
        {
            ChangesRoom = true;
            yield return WaitFor(() => Only<StackingMachine>().IsPowered, "there is power", 20f);
            Only<Recycler>().ServerSwitch(false);
            Draggable locker = Object.FindObjectsByType<Draggable>(FindObjectsSortMode.None)
                .Where(piece => piece.name.StartsWith("Locker")).OrderBy(piece => Vector3.Distance(piece.transform.position, At(5, 0))).First();
            Vector3 behind = At(2, 5) + new Vector3(-0.3f, ConveyorBelt.Top, 0f);
            locker.transform.position = behind;
            Teleport(Body, behind + new Vector3(0.2f, 0f, -0.2f));
            yield return Hold(0.2f);
            Lever.ServerSet(1);
            float pane = At(4, 5).x + 0.5f;
            float furthest = float.NegativeInfinity;
            for (float end = Time.time + 6f; Time.time < end && Vector3.Distance(Body.transform.position, At(2, 4)) > 0.6f;)
            {
                furthest = Mathf.Max(furthest, Body.transform.position.x);
                yield return null;
            }

            Assert.Less(furthest, pane, "they stay on this side of the glass");
            Assert.Less(Vector3.Distance(Body.transform.position, At(2, 4)), 0.7f, "and the belts take them on");
        }

        [UnityTest]
        public IEnumerator ALocker_PushesNobodyGettingUpOutThroughTheGlass()
        {
            ChangesRoom = true;
            yield return WaitFor(() => Only<StackingMachine>().IsPowered, "there is power", 20f);
            Only<Recycler>().ServerSwitch(false);
            Draggable locker = Object.FindObjectsByType<Draggable>(FindObjectsSortMode.None)
                .Where(piece => piece.name.StartsWith("Locker")).OrderBy(piece => Vector3.Distance(piece.transform.position, At(5, 0))).First();
            Vector3 behind = At(3, 5) + new Vector3(-0.35f, ConveyorBelt.Top, 0f);
            locker.transform.position = behind;
            Teleport(Body, At(4, 5) + new Vector3(-0.15f, ConveyorBelt.Top, 0f));
            yield return Hold(0.2f);
            Ragdoll ragdoll = Body.GetComponentInChildren<Ragdoll>();
            ragdoll.ServerKnockdown(0.6f);
            yield return WaitFor(() => ragdoll.IsGettingUp, "they start to get up", 8f);
            Lever.ServerSet(1);
            float pane = At(4, 5).x + 0.5f;
            float furthest = float.NegativeInfinity;
            for (float end = Time.time + 3f; Time.time < end && ragdoll.IsGettingUp;)
            {
                furthest = Mathf.Max(furthest, Body.transform.position.x);
                yield return null;
            }

            Assert.Less(furthest, pane, "they stay on this side of the glass while getting up");
            Lever.ServerSet(0);
        }

        [UnityTest]
        public IEnumerator Ian_RidesTheBelt_AndIsLaunchedByTheDriver()
        {
            ChangesRoom = true;
            Recycler recycler = Only<Recycler>();
            yield return WaitFor(() => Only<StackingMachine>().IsPowered && recycler.IsRunning, "there is power", 20f);
            // Keep someone in the room so Ian is awake (npcs.md: sleeps past 24 m).
            Teleport(Body, At(5, 2));
            NpcActor prefab = null;
            Assert.IsTrue(NpcCatalog.Instance != null && NpcCatalog.Instance.TryGet("ian", out prefab), "the catalog has Ian");
            NpcActor ian = SubSystems.Get<NpcSubSystem>().ServerSpawn(prefab, At(2, 5) + (Vector3.up * ConveyorBelt.Top), Quaternion.identity);
            Assert.IsNotNull(ian);
            yield return Hold(0.4f);

            Lever.ServerSet(1);
            yield return WaitFor(() => recycler.Halted, "Ian stops the recycler as he rides through it", 6f);
            yield return WaitFor(() => Vector3.Distance(ian.transform.position, At(0, 2)) < 0.9f,
                $"the belts carry Ian round the bend (now at {ian.transform.position - At(0, 0)})", 12f);
            Lever.ServerSet(0);
            yield return Hold(0.3f);

            ian.GetComponent<Rigidbody>().MovePosition(At(0, 0) + (Vector3.up * ConveyorBelt.Top));
            ian.transform.position = At(0, 0) + (Vector3.up * ConveyorBelt.Top);
            Physics.SyncTransforms();
            yield return Hold(0.3f);
            Press(Only<LaunchConsole>(), "Launch");
            yield return WaitFor(() => ian.transform.position.x < At(-3, 0).x, $"Ian flies out into space, not at {ian.transform.position - At(0, 0)}", 8f);
        }

        [UnityTest]
        public IEnumerator ARiddenJanicart_IsLaunchedWithItsRider()
        {
            ChangesRoom = true;
            yield return WaitFor(() => Only<StackingMachine>().IsPowered, "there is power", 20f);
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            Vector3 hall = new(8f, 0f, -6f);
            PlaceResult placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset("Janicart"), hall, Direction.West, replaceExisting: false);
            Assert.IsTrue(placed.Success, "a janicart spawns");
            RiddenVehicle cart = placed.Instance.GetComponent<RiddenVehicle>();
            Vector3 plate = At(0, 0) + (Vector3.up * ConveyorBelt.Top);
            cart.transform.position = plate;
            Teleport(Body, plate + (Vector3.right * 0.4f));
            yield return Hold(0.3f);

            Body.GetComponent<HumanoidBodyStateMachine>().ServerTrySit(cart);
            yield return WaitFor(() => cart.Phase == SeatPhase.Seated, "the rider is on the cart", 5f);
            Press(Only<LaunchConsole>(), "Launch");
            Transform hips = Body.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Hips);
            yield return WaitFor(() => hips.position.x < At(-2, 0).x && cart.transform.position.x < At(-2, 0).x,
                $"both fly out, not rider at {hips.position - At(0, 0)} and cart at {cart.transform.position - At(0, 0)}", 8f);
        }

        [UnityTest]
        public IEnumerator TwoCrates_WaitAtAnOpenBeltEnd_InsteadOfMerging()
        {
            ChangesRoom = true;
            yield return WaitFor(() => Only<StackingMachine>().IsPowered, "there is power", 20f);
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            Vector3 firstBelt = new(9f, 0f, -6f);
            Vector3 secondBelt = new(8f, 0f, -6f);
            Vector3 leverTile = new(9f, 0f, -5f);
            ConveyorBelt a = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset(AssemblyNames.ConveyorBelt), firstBelt, Direction.West, replaceExisting: false).Instance.GetComponent<ConveyorBelt>();
            ConveyorBelt b = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset(AssemblyNames.ConveyorBelt), secondBelt, Direction.West, replaceExisting: false).Instance.GetComponent<ConveyorBelt>();
            ConveyorLever lever = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset(AssemblyNames.ConveyorLever), leverTile, Direction.South, replaceExisting: false).Instance.GetComponent<ConveyorLever>();
            foreach (Component linked in new Component[] { a, b, lever })
            {
                ((IPersistentSetup)linked.GetComponent<MachineLink>()).RestoreSetup("{\"id\":910}");
            }

            Draggable[] crates = Object.FindObjectsByType<Draggable>(FindObjectsSortMode.None)
                .Where(piece => piece.name.StartsWith("SupplyCrate")).Take(2).ToArray();
            Assert.AreEqual(2, crates.Length, "two supply crates in the test hall");
            crates[0].transform.position = secondBelt + (Vector3.up * ConveyorBelt.Top);
            crates[1].transform.position = firstBelt + (Vector3.up * ConveyorBelt.Top);
            yield return Hold(0.3f);

            lever.ServerSet(1);
            yield return WaitFor(() => crates[0].transform.position.x < secondBelt.x - 0.55f, "the first crate rolls off the end", 5f);
            yield return Hold(2.5f);
            float apart = Vector3.Distance(crates[0].transform.position, crates[1].transform.position);
            Assert.Greater(apart, 0.6f, $"the second crate waits behind the first instead of sliding into it ({apart:F2} m apart)");
            lever.ServerSet(0);
        }

        [UnityTest]
        public IEnumerator AMultitool_MovesTheConsoleToAnotherStacker()
        {
            ChangesRoom = true;
            StackingMachine old = Only<StackingMachine>();
            StackingConsole console = Only<StackingConsole>();
            int link = console.GetComponent<MachineLink>().Id;
            Assert.AreEqual(link, old.GetComponent<MachineLink>().Id);
            Vector3 free = new(9f, 0f, -6f);
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            GameObject other = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset("StackingMachine"), free, Direction.North, replaceExisting: false).Instance;

            EmptyHands(Body);
            AssemblyItemSpawner.GiveOrDrop("Multitool", 1, Body.GetComponent<Hands>().SelectedHand, Body.transform.position);
            Vector3 front = console.transform.position + console.transform.forward;
            Teleport(Body, new Vector3(front.x, Body.transform.position.y, front.z));
            yield return Hold(0.5f);
            Assert.IsNull(Use(console.gameObject, console.transform.position + Vector3.up, "link.save"));
            yield return Hold(1.2f);
            Teleport(Body, new Vector3(free.x - 1f, Body.transform.position.y, free.z));
            yield return Hold(0.5f);
            Assert.IsNull(Use(other, free + (Vector3.up * 0.5f), "link.set"));
            yield return WaitFor(() => other.GetComponent<MachineLink>().Id == link, "the new machine has the console's link", 3f);
            Assert.AreEqual(0, old.GetComponent<MachineLink>().Id, "and the old one lost it");
        }

        [UnityTest]
        public IEnumerator RenumberingAnOpenBlastDoor_LeavesItOpen()
        {
            ChangesRoom = true;
            BlastDoor door = DoorOf(3);
            door.ServerSetOpen(true);
            ((IPersistentSetup)door).RestoreSetup("{\"open\":false,\"sealsFor\":7}");
            Assert.IsTrue(door.IsOpen, "only its launches changed");
            ((IPersistentSetup)door).RestoreSetup("{\"open\":true,\"sealsFor\":7}");
            ((IPersistentSetup)door).RestoreSetup("{\"open\":false,\"sealsFor\":7}");
            Assert.IsFalse(door.IsOpen, "its start did");
            yield return null;
        }

        private string Use(GameObject target, Vector3 point, string verb) =>
            Body.GetComponent<InteractionController>().RunInteractionForTesting(target, point, verb, IntentType.Help);

        /// <summary>How many the console says the stacking machine holds.</summary>
        private static int Held(string sheets)
        {
            List<PanelRow> rows = new();
            Only<StackingConsole>().DescribePanel(rows);
            return rows.Where(row => row.Label == sheets).Sum(row => int.Parse(row.Value));
        }

        private static ConveyorLever Lever => Only<ConveyorLever>();

        private static ConveyorBelt[] Belts => Object.FindObjectsByType<ConveyorBelt>(FindObjectsSortMode.None);

        /// <summary>A tile of the room by MetaStation's count from its mass driver, y down, as <c>room()</c> has it in the map's generator.</summary>
        private static Vector3 At(int x, int y)
        {
            Vector3 driver = Only<MassDriver>().transform.position;
            return new Vector3(driver.x + x, driver.y, driver.z - y);
        }

        private static BlastDoor DoorOf(int link) => Object.FindObjectsByType<BlastDoor>(FindObjectsSortMode.None)
            .Single(door => door.GetComponent<MachineLink>().Id == link);

        private static void Press(IMachinePanel panel, string label) => panel.ServerPanelAction(ActionOf(panel, label));

        private static int ActionOf(IMachinePanel panel, string label) => ButtonsOf(panel).Single(button => button.Text == label).Action;

        private static PanelButton[] ButtonsOf(IMachinePanel panel)
        {
            List<PanelRow> rows = new();
            panel.DescribePanel(rows);
            return rows.SelectMany(row => row.Buttons).ToArray();
        }

        private static int TimerDownOf(IMachinePanel panel) => RowOf(panel, "Timer").Buttons.First().Action;

        private static string DoorsOf(IMachinePanel panel) => RowOf(panel, "Blast doors").Value;

        private static PanelRow RowOf(IMachinePanel panel, string label)
        {
            List<PanelRow> rows = new();
            panel.DescribePanel(rows);
            return rows.Single(row => row.Label == label);
        }

        /// <summary>Whoever a door shut there would find in its doorway.</summary>
        private static IReadOnlyList<Entity> BodiesAt(Vector3 place)
        {
            GameObject volume = new("Doorway");
            volume.transform.position = place;
            BoxCollider box = volume.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(1f, 3f, 1f);
            AirlockDoorway doorway = new();
            doorway.Scan(box, safetiesOn: true);
            Object.DestroyImmediate(volume);
            return doorway.Bodies;
        }

        /// <summary>The body goes up to the console and opens its window.</summary>
        private IEnumerator Open(LaunchConsole console)
        {
            EmptyHands(Body);
            Vector3 front = console.transform.position + console.transform.forward;
            Teleport(Body, new Vector3(front.x, Body.transform.position.y, front.z));
            yield return Hold(0.5f);
            string refusal = Body.GetComponent<InteractionController>().RunInteractionForTesting(console.gameObject,
                console.transform.position + Vector3.up, "OpenMachineInterfaceInteraction", IntentType.Help);
            Assert.IsNull(refusal);
            yield return Hold(0.5f);
        }

        private static T Only<T>()
            where T : Component => Object.FindObjectsByType<T>(FindObjectsSortMode.None).Single();
    }
}
