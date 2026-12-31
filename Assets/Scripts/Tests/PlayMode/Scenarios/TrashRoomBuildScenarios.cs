using System.Collections;
using System.Linq;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Assembly;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.TrashRoom;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Npc;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface.Components;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SS3D.Tests
{
    // Guards: the crew builds belts, a lever, glass panes and a door button, by /tg/'s rules for what a lever takes, and pries them up again; a multitool sets the speed and the power (design construction.md §7, disposal.md "The trash room") · Not cheaper because: every step goes through a click's discovery, the tile map and the network
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Disposal)]
    public class TrashRoomBuildScenarios : ScenarioFixture
    {
        /// <summary>The empty south-east corner of the hall; its east wall stands at x 13. Pipes run under some of it, on bare plating.</summary>
        private static readonly Vector3 Corner = new(8f, 0f, -6f);

        private const string CableName = "Cables";

        private string _warning;

        protected override string StationFixture => "Builds/Game/Data/StationTemplates/disposaltest.json";

        protected override bool ChecksRoomAir => false;

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        private Hand Hand => Body.GetComponent<Hands>().SelectedHand;

        [UnityTest]
        public IEnumerator BeltsAndLever_AreLaidAndLinkedAsInTg()
        {
            ChangesRoom = true;
            Vector3 first = Corner + Vector3.right;
            Vector3 second = first + Vector3.left;
            Vector3 post = Corner + new Vector3(1f, 0f, 1f);
            yield return StandAt(Corner, Vector3.right);
            Item steel = Give("SteelSheet", 12);
            ActionMessageSubSystem messages = SubSystems.Get<ActionMessageSubSystem>();
            messages.ClientWarningReceived += Hear;

            // An engineer comes with cable in the backpack.
            foreach (Item carried in AllOf("ElectricalCable")) carried.Delete();
            yield return Hold(0.3f);
            yield return Refused(post, "ConstructionBuildConveyorLever", "a lever with no belts in sight");
            yield return Refused(Corner, "ConstructionBuildConveyorBelt", "a belt under the builder");
            yield return Build(first, "ConstructionBuildConveyorBelt", TileLayer.FurnitureBase, Direction.West);
            Assert.AreEqual(10, steel.StackCount, "a belt takes two sheets");
            yield return Refused(post, "ConstructionBuildConveyorLever", "a lever without cable");
            Item cable = AssemblyItemSpawner.SpawnDropped("ElectricalCable", 5, Corner + (Vector3.up * 0.3f), 0f, isLogged: false, snapToSurface: false);
            yield return Hold(0.5f);
            yield return Build(post, "ConstructionBuildConveyorLever", TileLayer.FurnitureBase, Direction.South);
            Assert.AreEqual((9, 3), (steel.StackCount, cable.StackCount));

            ConveyorLever lever = At(post, TileLayer.FurnitureBase, Direction.North).GetComponent<ConveyorLever>();
            ConveyorBelt belt = BeltAt(first);
            Assert.AreNotEqual(0, Number(lever));
            Assert.AreEqual(Number(lever), Number(belt), "the lever takes the belt in sight");
            Assert.AreEqual(2, Object.FindObjectsByType<MachineLink>(FindObjectsSortMode.None).Count(link => link.Id == Number(lever)), "and no other machine");

            Click(belt.gameObject, first, "extend");
            yield return WaitFor(() => At(second, TileLayer.FurnitureBase, Direction.North) != null, "steel on a belt lays the next", 3f);
            ConveyorBelt next = BeltAt(second);
            Assert.AreEqual((Direction.West, Number(lever), 7), (next.GetComponent<PlacedTileObject>().Direction, Number(next), steel.StackCount));
            yield return Refused(first, "extend", "a belt on a belt", belt.gameObject);
            messages.ClientWarningReceived -= Hear;

            lever.ServerSet(1);
            yield return WaitFor(() => belt.Run == 1 && next.Run == 1, "the lever runs both", 10f);

            // A lever put down over the running line is off, and setting its speed only slows the line.
            Direction faces = lever.GetComponent<PlacedTileObject>().Direction;
            int number = Number(lever);
            lever.GetComponent<NetworkObject>().Despawn();
            yield return WaitFor(() => At(post, TileLayer.FurnitureBase, Direction.North) == null, "the lever is gone", 3f);
            lever = Place(AssemblyNames.ConveyorLever, post, faces).GetComponent<ConveyorLever>();
            ((IPersistentSetup)lever.GetComponent<MachineLink>()).RestoreSetup($"{{\"id\":{number}}}");
            ((IMachinePanel)lever).ServerPanelAction(5);
            Vector3 onTop = belt.transform.position + (Vector3.up * ConveyorBelt.Top);
            Assert.AreEqual((0, 1, 1), (lever.Setting, belt.Run, next.Run), "the line runs on");
            Assert.AreEqual(1f, belt.VelocityAt(onTop, uint.MaxValue, centred: false).magnitude, 0.001f, "at a second a tile");
            lever.ServerSet(0);

            Messages(true);
            Vector3 wall = new(12f, 0f, Corner.z);
            ConveyorBelt last = Place(AssemblyNames.ConveyorBelt, wall, Direction.East).GetComponent<ConveyorBelt>();
            yield return StandAt(wall + Vector3.left, Vector3.right);
            yield return Refused(wall, "extend", "a belt into a wall", last.gameObject);
            Messages(false);
            Assert.AreEqual(7, steel.StackCount);

            Give("Crowbar", 1);
            yield return StandAt(post + Vector3.right, Vector3.left);
            int sheets = Count("SteelSheet");
            int lengths = Count("ElectricalCable");
            yield return TakeApart(lever.gameObject, post, "AssemblyDismantleConveyorLever");
            Assert.AreEqual((sheets + 1, lengths + 2), (Count("SteelSheet"), Count("ElectricalCable")), "the lever's sheet and cable come back");
            float began = Time.time;
            yield return TakeApart(belt.gameObject, first, "AssemblyDismantleConveyorBelt");
            Assert.Greater(Time.time - began, 4f, "a belt takes four seconds to pry up");
            Assert.AreEqual(sheets + 3, Count("SteelSheet"), "the belt's sheets come back");
        }

        [UnityTest]
        public IEnumerator Multitool_SetsTheSpeed_AndPutsABeltOnItsCable()
        {
            ChangesRoom = true;
            Vector3 cell = Corner + Vector3.right;
            Vector3 post = Corner + new Vector3(1f, 0f, 1f);
            ConveyorBelt belt = Place(AssemblyNames.ConveyorBelt, cell, Direction.West).GetComponent<ConveyorBelt>();
            ConveyorLever lever = Place(AssemblyNames.ConveyorLever, post, Direction.South).GetComponent<ConveyorLever>();
            foreach (IPersistentSetup link in new[] { lever.GetComponent<MachineLink>(), belt.GetComponent<MachineLink>() })
            {
                link.RestoreSetup("{\"id\":900}");
            }

            yield return StandAt(Corner, Vector3.right);
            Give("Multitool", 1);
            yield return Hold(0.3f);

            Click(lever.gameObject, post, "speed");
            yield return WaitFor(() => Window() != null, "the speed window opens", 3f);
            yield return Hold(0.3f);
            for (int i = 0; i < 2; i++)
            {
                Button slower = Window().Query<Button>().ToList().Single(button => button.text == "+0.1");
                using NavigationSubmitEvent press = NavigationSubmitEvent.GetPooled();
                press.target = slower;
                slower.SendEvent(press);
                yield return Hold(0.4f);
            }

            lever.ServerSet(1);
            yield return WaitFor(() => belt.Run == 1, "the room's power runs it", 10f);
            Vector3 onTop = belt.transform.position + (Vector3.up * ConveyorBelt.Top);
            Assert.AreEqual(1f / 0.7f, belt.VelocityAt(onTop, uint.MaxValue, centred: false).magnitude, 0.001f,
                "two presses make it 0.7 seconds a tile");
            yield return StandAt(Corner + (Vector3.back * 2f), Vector3.right);
            yield return CarriesAt(2f, belt, lever);
            yield return CarriesAt(20f, belt, lever);
            yield return StandAt(Corner, Vector3.right);

            Click(belt.gameObject, cell, "wire");
            yield return Hold(3f);
            Assert.AreEqual(1, belt.Run, "with no cable under it the room still feeds it");
            Place(CableName, cell, Direction.North);
            yield return WaitFor(() => belt.Run == 0, "a dead cable does not run it", 10f);
            Place(CableName, cell + Vector3.right, Direction.North);
            FuelPowerGenerator generator = Place(AssemblyNames.PacManGenerator, cell + Vector3.right, Direction.North).GetComponent<FuelPowerGenerator>();
            Assert.IsTrue(generator.ServerSetRunning(true));
            yield return WaitFor(() => belt.Run == 1, "a live one does", 10f);
            generator.ServerSetRunning(false);
            yield return WaitFor(() => belt.Run == 0, "and stops with it", 10f);
            Click(belt.gameObject, cell, "wire");
            yield return WaitFor(() => belt.Run == 1, "back on the room's power", 10f);
        }

        [UnityTest]
        public IEnumerator Panes_GoOnTheSideClicked_AndTheButtonOnTheWallAhead()
        {
            ChangesRoom = true;
            Vector3 cell = Corner + new Vector3(4f, 0f, 2f);
            yield return StandAt(cell + Vector3.left, Vector3.right);
            Item glass = Give("GlassSheet", 5);
            yield return Hold(0.3f);
            yield return Build(cell, "ConstructionBuildGlassPane", TileLayer.GlassPane, Direction.East, Vector3.right * 0.4f);
            yield return Build(cell, "ConstructionBuildGlassPane", TileLayer.GlassPane, Direction.North, Vector3.forward * 0.4f);
            Assert.AreEqual(3, glass.StackCount);
            Assert.IsNotNull(TryClick(Floor(cell), cell + (Vector3.right * 0.4f), "ConstructionBuildGlassPane"), "a side takes one pane");

            Give("Crowbar", 1);
            yield return Hold(0.3f);
            GameObject pane = At(cell, TileLayer.GlassPane, Direction.East).gameObject;
            yield return TakeApart(pane, cell + (Vector3.right * 0.45f), "AssemblyDismantleGlassPane");
            Assert.IsNotNull(At(cell, TileLayer.GlassPane, Direction.North), "the tile's other pane stays");

            Vector3 wall = new(13f, 0f, Corner.z);
            yield return StandAt(wall + Vector3.left, Vector3.right);
            Give("SteelSheet", 2);
            yield return Hold(0.3f);
            yield return Build(wall, "ConstructionBuildDoorButton", TileLayer.WallMountHigh, Direction.West);
            DoorButton button = At(wall, TileLayer.WallMountHigh, Direction.West).GetComponent<DoorButton>();
            Assert.IsNotNull(button);
            Give("Crowbar", 1);
            yield return Hold(0.3f);
            int sheets = Count("SteelSheet");
            yield return TakeApart(button.gameObject, wall + new Vector3(-0.5f, 1f, 0f), "AssemblyDismantleDoorButton");
            Assert.AreEqual(sheets + 1, Count("SteelSheet"), "its sheet comes back");
        }

        [UnityTest]
        public IEnumerator ABeltUnderACrate_RaisesIt_AndPryingUpASlowBelt_HaltsIt()
        {
            ChangesRoom = true;
            Vector3 cell = Corner + Vector3.right;
            Vector3 post = Corner + new Vector3(1f, 0f, 1f);
            Draggable crate = Object.FindObjectsByType<Draggable>(FindObjectsSortMode.None).First(piece => piece.name.StartsWith("SupplyCrate"));
            crate.transform.position = cell;
            yield return Hold(0.3f);

            ConveyorBelt belt = Place(AssemblyNames.ConveyorBelt, cell, Direction.West).GetComponent<ConveyorBelt>();
            yield return WaitFor(() => crate.transform.position.y > ConveyorBelt.Top - 0.02f, "the resting crate climbs up onto the new belt", 2f);

            ConveyorLever lever = Place(AssemblyNames.ConveyorLever, post, Direction.South).GetComponent<ConveyorLever>();
            foreach (IPersistentSetup link in new[] { lever.GetComponent<MachineLink>(), belt.GetComponent<MachineLink>() })
            {
                link.RestoreSetup("{\"id\":905}");
            }

            // Very slow belt (10 s a tile): without Halt on pry-up the crate would creep on for half a metre.
            ((IMachinePanel)lever).ServerPanelAction(95);
            lever.ServerSet(1);
            yield return WaitFor(() => belt.Run == 1, "the slow belt runs", 10f);
            Vector3 start = crate.transform.position;
            yield return WaitFor(() => Vector3.Distance(start, crate.transform.position) > 0.03f, "the crate begins to move", 5f);

            belt.GetComponent<NetworkObject>().Despawn();
            yield return Hold(0.2f);
            Vector3 stopped = crate.transform.position;
            yield return Hold(1.5f);
            Assert.Less(Vector3.Distance(stopped, crate.transform.position), 0.05f, "it halts when the belt is pried up");
            Assert.Less(crate.transform.position.y, 0.05f, "and drops back to the floor");

            // A dead creature under a newly built belt rises onto it too.
            Vector3 corpseCell = cell + Vector3.right;
            NpcActor ianPrefab = null;
            Assert.IsTrue(NpcCatalog.Instance != null && NpcCatalog.Instance.TryGet("ian", out ianPrefab), "the catalog has Ian");
            NpcActor ian = SubSystems.Get<NpcSubSystem>().ServerSpawn(ianPrefab, corpseCell, Quaternion.identity);
            Assert.IsNotNull(ian);
            ian.Health.ServerKill();
            yield return Hold(0.2f);
            Place(AssemblyNames.ConveyorBelt, corpseCell, Direction.West);
            yield return WaitFor(() => ian.transform.position.y > ConveyorBelt.Top - 0.02f, "a corpse rises onto a belt built under it", 2f);
        }

        [UnityTest]
        public IEnumerator ABeltUnderACarp_LeavesItHovering_AndWedgedCrates_PassBeforeAMachine()
        {
            ChangesRoom = true;
            Vector3 carpCell = Corner + new Vector3(3f, 0f, 1f);
            yield return StandAt(Corner + (Vector3.forward * 2f), Vector3.right);
            NpcActor carpPrefab = null;
            Assert.IsTrue(NpcCatalog.Instance != null && NpcCatalog.Instance.TryGet("carp", out carpPrefab), "the catalog has carp");
            NpcActor carp = SubSystems.Get<NpcSubSystem>().ServerSpawn(carpPrefab, carpCell + (Vector3.up * carpPrefab.Profile.HoverHeight), Quaternion.identity);
            Assert.IsNotNull(carp);
            // Stun the carp so it stays on the tile instead of swimming off toward the player before the belt goes down.
            Assert.IsTrue(carp.Health.ServerApplyHit(new CreatureHit(0f, 0f, 100f, 5f, carpCell)));
            yield return Hold(0.3f);
            Assert.Less(Vector2.Distance(new Vector2(carp.transform.position.x, carp.transform.position.z), new Vector2(carpCell.x, carpCell.z)), 0.35f,
                "the stunned carp stays over the tile");
            GameObject carpBelt = Place(AssemblyNames.ConveyorBelt, carpCell, Direction.West);
            yield return Hold(0.6f);
            Assert.Greater(carp.transform.position.y, ConveyorBelt.Top + 0.35f, "a belt built under a carp doesn't pull it down");

            // Once dead, a belt built under the carp raises it above CorpseHeight, and prying the belt up settles it back to CorpseHeight (not 0).
            carpBelt.GetComponent<NetworkObject>().Despawn();
            carp.Health.ServerKill();
            float restHeight = carpPrefab.Profile.CorpseHeight;
            yield return WaitFor(() => Mathf.Abs(carp.transform.position.y - restHeight) < 0.03f, "the dead carp rests at CorpseHeight", 2f);
            carpBelt = Place(AssemblyNames.ConveyorBelt, carpCell, Direction.West);
            yield return WaitFor(() => carp.transform.position.y > ConveyorBelt.Top + restHeight - 0.03f,
                "a belt built under a dead carp raises it to belt top plus CorpseHeight", 2f);
            carpBelt.GetComponent<NetworkObject>().Despawn();
            yield return Hold(0.5f);
            Assert.AreEqual(restHeight, carp.transform.position.y, 0.03f, "prying the belt up leaves the dead carp at CorpseHeight, not sunk into the floor");
            NpcSubSystem.ServerDespawn(carp);

            // A short line ending at a stacking machine: two crates wedged at a narrow gap still come free when the last belt is clear.
            Vector3 machineCell = Corner;
            Vector3 b1 = Corner + new Vector3(1f, 0f, 0f);
            Vector3 b2 = Corner + new Vector3(2f, 0f, 0f);
            Vector3 b3 = Corner + new Vector3(3f, 0f, 0f);
            Vector3 post = Corner + new Vector3(1f, 0f, 1f);
            Place("StackingMachine", machineCell, Direction.North);
            Place(AssemblyNames.GlassPane, b2, Direction.North);
            Place(AssemblyNames.GlassPane, b2, Direction.South);
            ConveyorBelt belt1 = Place(AssemblyNames.ConveyorBelt, b1, Direction.West).GetComponent<ConveyorBelt>();
            ConveyorBelt belt2 = Place(AssemblyNames.ConveyorBelt, b2, Direction.West).GetComponent<ConveyorBelt>();
            ConveyorBelt belt3 = Place(AssemblyNames.ConveyorBelt, b3, Direction.West).GetComponent<ConveyorBelt>();
            ConveyorLever lever = Place(AssemblyNames.ConveyorLever, post, Direction.South).GetComponent<ConveyorLever>();
            foreach (Component linked in new Component[] { lever, belt1, belt2, belt3 })
            {
                ((IPersistentSetup)linked.GetComponent<MachineLink>()).RestoreSetup("{\"id\":906}");
            }

            Draggable[] crates = Object.FindObjectsByType<Draggable>(FindObjectsSortMode.None)
                .Where(piece => piece.name.StartsWith("SupplyCrate")).Take(2).ToArray();
            Assert.AreEqual(2, crates.Length);
            crates[0].transform.position = b3 + new Vector3(0f, ConveyorBelt.Top, 0.44f);
            crates[1].transform.position = b3 + new Vector3(0.25f, ConveyorBelt.Top, -0.44f);
            lever.ServerSet(1);
            yield return WaitFor(() => belt3.Run == 1, "the line runs", 10f);
            yield return WaitFor(() => crates.Any(crate => crate.transform.position.x < b1.x + 0.35f),
                "wedged crates slip past each other and reach the belt before the machine", 8f);
            yield return Hold(2f);
            float apart = Vector3.Distance(crates[0].transform.position, crates[1].transform.position);
            Assert.Greater(apart, 0.5f, $"once a crate stands on the last belt before the machine, the next waits behind it ({apart:F2} m apart)");
            lever.ServerSet(0);
        }

        /// <summary>A crate and an item go along at the lever's speed, however slow, and the crate stops when the belt does.</summary>
        private IEnumerator CarriesAt(float secondsPerTile, ConveyorBelt belt, ConveyorLever lever)
        {
            ((IMachinePanel)lever).ServerPanelAction(Mathf.RoundToInt((secondsPerTile - 0.7f) * 10f));
            Vector3 start = belt.transform.position + (Vector3.right * 0.4f);
            Draggable crate = Object.FindObjectsByType<Draggable>(FindObjectsSortMode.None).First(piece => piece.name.StartsWith("SupplyCrate"));
            crate.transform.position = start;
            Item item = AssemblyItemSpawner.SpawnDropped("Crowbar", 1, start + (Vector3.up * 0.4f), 0f, isLogged: false, snapToSurface: false);
            yield return Hold(0.5f);
            Vector3 crateFrom = crate.transform.position;
            Vector3 itemFrom = item.transform.position;
            float began = Time.time;
            yield return Hold(1f);
            float metres = (Time.time - began) / secondsPerTile;
            Assert.AreEqual(metres, crateFrom.x - crate.transform.position.x, 0.02f + (metres * 0.2f), $"the crate at {secondsPerTile} s a tile");
            Assert.AreEqual(metres, itemFrom.x - item.transform.position.x, 0.02f + (metres * 0.2f), $"the item at {secondsPerTile} s a tile");
            Assert.Greater(itemFrom.x - item.transform.position.x, metres * 0.5f, "it does not lie still");
            Assert.Greater(crateFrom.x - crate.transform.position.x, metres * 0.5f, "nor does the crate");

            lever.ServerSet(0);
            yield return Hold(0.3f);
            crateFrom = crate.transform.position;
            yield return Hold(1f);
            Assert.Less(Vector3.Distance(crateFrom, crate.transform.position), 0.02f, "it stops with the belt");
            crate.transform.position = Corner + (Vector3.forward * 4f);
            item.Delete();
            ((IMachinePanel)lever).ServerPanelAction(Mathf.RoundToInt((0.7f - secondsPerTile) * 10f));
            lever.ServerSet(1);
            yield return Hold(0.3f);
        }

        private void Hear(string text) => _warning = text;

        private void Messages(bool heard)
        {
            ActionMessageSubSystem messages = SubSystems.Get<ActionMessageSubSystem>();
            messages.ClientWarningReceived -= Hear;
            if (heard)
            {
                messages.ClientWarningReceived += Hear;
            }
        }

        private IEnumerator Refused(Vector3 cell, string verb, string what, GameObject target = null)
        {
            _warning = null;
            Click(target != null ? target : Floor(cell), cell, verb);
            yield return WaitFor(() => _warning != null, $"{what} is refused with a word", 3f);
            yield return Hold(1.2f);
        }

        private GameObject Place(string tile, Vector3 cell, Direction facing)
        {
            PlaceResult placed = Tiles.Construction.TryPlaceTile((TileObjectSo)Tiles.GetAsset(tile), cell, facing, replaceExisting: false);
            Assert.IsTrue(placed.Success, $"{tile} at {cell}");
            return placed.Instance;
        }

        private static int Number(Component machine) => machine.GetComponent<MachineLink>().Id;

        private static DiegeticDeviceShell Window() => Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None)
            .Select(document => document.rootVisualElement?.Q<DiegeticDeviceShell>()).FirstOrDefault(shell => shell != null);

        private IEnumerator StandAt(Vector3 cell, Vector3 facing)
        {
            Teleport(Body, new Vector3(cell.x, Body.transform.position.y, cell.z));
            Body.transform.rotation = Quaternion.LookRotation(facing);
            yield return Hold(0.5f);
            Physics.SyncTransforms();
        }

        private Item Give(string asset, int count)
        {
            EmptyHands(Body);
            AssemblyItemSpawner.GiveOrDrop(asset, count, Hand, Body.transform.position);
            Assert.IsNotNull(Hand.ItemInHand, $"{asset} goes in the hand");
            return Hand.ItemInHand;
        }

        private IEnumerator Build(Vector3 cell, string step, TileLayer layer, Direction facing, Vector3 clicked = default)
        {
            yield return Hold(0.3f);
            Click(Floor(cell), cell + clicked, step);
            yield return WaitFor(() => At(cell, layer, facing) != null, $"{step} at {cell}", 6f);
            Assert.AreEqual(facing, At(cell, layer, facing).Direction, $"{step} at {cell} is turned");
        }

        private IEnumerator TakeApart(GameObject target, Vector3 point, string step)
        {
            Click(target, point, step);
            yield return WaitFor(() => target == null, step, 8f);
            yield return Hold(0.5f);
        }

        private void Click(GameObject target, Vector3 point, string verb)
        {
            string refusal = TryClick(target, point, verb);
            Assert.IsNull(refusal, $"{verb} on {target.name}: {refusal}");
        }

        private string TryClick(GameObject target, Vector3 point, string verb) =>
            Body.GetComponent<InteractionController>().RunInteractionForTesting(target, point + (Vector3.up * 0.1f), verb, IntentType.Help);

        private static GameObject Floor(Vector3 cell)
        {
            PlacedTileObject turf = At(cell, TileLayer.Turf, Direction.North);
            return (turf != null ? turf : At(cell, TileLayer.Plenum, Direction.North)).gameObject;
        }

        private static ConveyorBelt BeltAt(Vector3 cell) => At(cell, TileLayer.FurnitureBase, Direction.North).GetComponent<ConveyorBelt>();

        private static PlacedTileObject At(Vector3 cell, TileLayer layer, Direction side) =>
            Tiles.QueryService.TryGetOccupant(Tiles.QueryService.WorldToTile(cell, Tiles.CurrentMap.MapId), layer, side, out ITileOccupant occupant)
            && occupant is PlacedTileObject placed
                ? placed
                : null;

        /// <summary>How much of a material there is, loose, held or packed: what is taken apart goes to a free hand first.</summary>
        private static int Count(string asset) => AllOf(asset).Sum(item => item.StackCount);

        private static Item[] AllOf(string asset) => Object.FindObjectsByType<Item>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(item => item.name.StartsWith(asset)).ToArray();
    }
}
