using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: what a disposal unit is given stays in it, comes back by Eject and travels the pipes when it flushes, bodies included (design disposal.md §2, §8) · Not cheaper because: crosses the prefab's container, unit and window, the interaction and HUD drop paths, tile pipes, the atmos ledger and body stowing in one host
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Disposal)]
    public class DisposalUnitScenarios : ScenarioFixture
    {
        /// <summary>Tiles of pipe from the unit east to the open end.</summary>
        private const int PipeLength = 4;

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        private HumanInventory Inventory => Body.GetComponent<HumanInventory>();

        private Item Held => Inventory.Hands.SelectedHand.ItemInHand;

        [UnityTest]
        public IEnumerator HeldItemGoesIn_AndTheWindowEjectsIt()
        {
            ChangesRoom = true;
            DisposalUnit unit = Place(pipes: false, out Vector3 cell);
            yield return Stand(cell);
            yield return Console.Expect("spawn Mop hand", "spawned in hand");
            Item mop = Held;

            string verbs = Verbs(unit);
            foreach (string verb in new[] { "DisposalDropInInteraction", "OpenMachineInterfaceInteraction" })
            {
                Assert.AreEqual(1, verbs.Split(new[] { ", " }, System.StringSplitOptions.None).Count(v => v == verb), verb + " once in: " + verbs);
            }

            yield return Use(unit, "DisposalDropInInteraction");
            yield return WaitFor(() => unit.Contents.ContainsItem(mop), "the mop is in the unit", 3f);
            Assert.IsNull(Held);
            yield return WaitFor(() => unit.Loaded, "the unit says it is loaded", 1f);
            StringAssert.Contains("Mop", ContainerContentsSetup.Capture(unit.Contents), "What is inside is saved with the station");

            yield return Use(unit, "OpenMachineInterfaceInteraction");
            yield return Hold(0.3f);
            DisposalUnitInterfaceController window = unit.GetComponent<DisposalUnitInterfaceController>();
            window.CmdSetActionControl(MachineInterfaceControlIds.Disposal.Eject, 0);
            yield return WaitFor(() => mop.Container == null, "Eject puts it out", 3f);
            Assert.AreEqual(HolderKind.None, mop.Holder.Kind);
            Assert.Less(Vector3.Distance(mop.transform.position, unit.transform.position), 2f, "Beside the unit");
        }

        [UnityTest]
        public IEnumerator HandleFlushesDownThePipe_AndTheOpenEndThrowsItOut()
        {
            ChangesRoom = true;
            DisposalUnit unit = Place(pipes: true, out Vector3 cell);
            yield return Stand(cell);
            yield return WaitFor(() => unit.Full, "a unit on a pipe starts ready", 3f);
            yield return Console.Expect("spawn Mop hand", "spawned in hand");
            Item mop = Held;
            yield return Use(unit, "DisposalDropInInteraction");
            yield return WaitFor(() => unit.Contents.ContainsItem(mop), "the mop is in the unit", 3f);
            Animator lids = unit.GetComponent<Animator>();
            yield return Hold(0.3f);
            Assert.IsTrue(lids.GetCurrentAnimatorStateInfo(0).IsName("Idle"), "Putting something in moves nothing");

            yield return Use(unit, "OpenMachineInterfaceInteraction");
            yield return Hold(0.3f);
            unit.GetComponent<DisposalUnitInterfaceController>().CmdSetControl(MachineInterfaceControlIds.Disposal.Handle, true);
            yield return WaitFor(() => unit.Flushing, "the handle flushes a ready unit", 5f);
            yield return WaitFor(() => lids.GetCurrentAnimatorStateInfo(0).IsName("DisposalBinFlush"), "a flush pulls them down", 1f);
            yield return WaitFor(() => !unit.Flushing && unit.Contents.ItemCount == 0, "it leaves", 4f);

            float farEnd = cell.x + PipeLength - 1;
            yield return WaitFor(() => mop != null && mop.Holder.Kind == HolderKind.None && mop.transform.position.x > farEnd - 0.5f,
                "the mop comes out of the far end", 6f);
            Assert.IsTrue(unit.Charging, "A flush starts the pump");
            Assert.IsFalse(unit.HandleDown);
        }

        [UnityTest]
        public IEnumerator PumpTakesTheRoomsAir_AndALoadedUnitFlushesItself()
        {
            ChangesRoom = true;
            DisposalUnit unit = Place(pipes: false, out Vector3 cell);
            yield return Stand(cell);
            yield return Hold(0.5f);
            Assert.IsFalse(unit.Full, "A unit with no pipe starts off");
            Assert.IsFalse(unit.Charging);

            MatterLedger ledger = SubSystems.Get<AtmosSubSystem>().LedgerSite.Ledger;
            double before = ledger.AccountJoules(MatterAccount.Disposal);
            unit.ServerSetPump(true, Body.NetworkObject);
            // The pump needs the area's power, which this room has no say in.
            unit.GetComponent<DisposalPowerConsumer>().PowerStatus = PowerStatus.Powered;
            unit.ServerAdvance(100f);
            Assert.IsTrue(unit.Full, "About ninety seconds of pumping");
            double taken = ledger.AccountJoules(MatterAccount.Disposal) - before;
            Assert.Greater(taken, 0d, "The air came out of the room");

            yield return Console.Expect("spawn Mop hand", "spawned in hand");
            Item mop = Held;
            yield return Use(unit, "DisposalDropInInteraction");
            yield return WaitFor(() => unit.Contents.ContainsItem(mop), "the mop is in the unit", 3f);
            for (float waited = 0f; !unit.Flushing && waited <= DisposalUnitRules.AutoFlushCheckSeconds; waited += 0.5f)
            {
                unit.ServerAdvance(0.5f);
            }

            Assert.IsTrue(unit.Flushing, "A loaded, ready unit flushes by itself");
            unit.ServerAdvance(DisposalUnitRules.FlushSeconds);

            // With no pipe the flush throws it straight back, air and all, and the pump starts over.
            Assert.AreEqual(before, ledger.AccountJoules(MatterAccount.Disposal), taken * 0.01d, "Its air went back");
            yield return WaitFor(() => mop.Container == null, "the mop is thrown back", 3f);
        }

        [UnityTest]
        public IEnumerator EjectWhileItFlushes_StillGivesItBack()
        {
            ChangesRoom = true;
            DisposalUnit unit = Place(pipes: true, out Vector3 cell);
            yield return Stand(cell);
            yield return WaitFor(() => unit.Full, "a unit on a pipe starts ready", 3f);
            yield return Console.Expect("spawn Mop hand", "spawned in hand");
            Item mop = Held;
            yield return Use(unit, "DisposalDropInInteraction");
            yield return WaitFor(() => unit.Contents.ContainsItem(mop), "the mop is in the unit", 3f);

            unit.ServerSetHandle(true, Body.NetworkObject);
            yield return WaitFor(() => unit.Flushing, "the handle flushes a ready unit", 5f);
            unit.ServerEject(Body.NetworkObject);

            Assert.AreEqual(0, unit.Contents.ItemCount);
            Assert.AreEqual(HolderKind.None, mop.Holder.Kind);
            yield return WaitFor(() => !unit.Flushing, "the empty flush still finishes", 4f);
            Assert.Less(Vector3.Distance(mop.transform.position, unit.transform.position), 2f, "Beside the unit, not down the pipe");
        }

        [UnityTest]
        public IEnumerator PullingTheHandleThenClimbingIn_GoesWithTheFlush()
        {
            ChangesRoom = true;
            DisposalUnit unit = Place(pipes: true, out Vector3 cell);
            yield return Stand(cell);
            yield return WaitFor(() => unit.Full, "a unit on a pipe starts ready", 3f);

            unit.ServerSetHandle(true, Body.NetworkObject);
            yield return Use(unit, "ClimbIntoDisposal");
            yield return WaitFor(() => unit.Holds(Body.gameObject), "there is time to climb in after the pull", 4f);
            Assert.IsFalse(unit.Flushing, "Inside before the flush starts");

            yield return WaitFor(() => StowRegistry.IsInPipe(Body.gameObject), "the rider goes down the pipe", 6f);
        }

        [UnityTest]
        public IEnumerator ClimbingIn_RidesThePipeToItsEnd()
        {
            ChangesRoom = true;
            DisposalUnit unit = Place(pipes: true, out Vector3 cell);
            yield return Stand(cell);
            yield return WaitFor(() => unit.Full, "a unit on a pipe starts ready", 3f);

            yield return Use(unit, "ClimbIntoDisposal");
            yield return WaitFor(() => StowRegistry.IsStowed(Body.gameObject), "the body climbs in", 5f);
            Assert.IsTrue(unit.Holds(Body.gameObject));
            yield return WaitFor(() => unit.Loaded, "the unit says it is loaded", 1f);

            unit.ServerSetHandle(true, null);
            yield return WaitFor(() => StowRegistry.IsInPipe(Body.gameObject), "the rider is in the pipe", 8f);
            yield return WaitFor(() => !StowRegistry.IsStowed(Body.gameObject), "the rider comes out", 8f);
            Assert.Greater(Body.transform.position.x, cell.x + PipeLength - 1.5f, "at the far end");
        }

        [UnityTest]
        public IEnumerator DestroyedUnit_LetsOutWhatItHeld()
        {
            ChangesRoom = true;
            DisposalUnit unit = Place(pipes: false, out Vector3 cell);
            yield return Stand(cell);
            yield return Console.Expect("spawn Mop hand", "spawned in hand");
            Item mop = Held;
            yield return Use(unit, "DisposalDropInInteraction");
            yield return WaitFor(() => unit.Contents.ContainsItem(mop), "the mop is in the unit", 3f);
            Assert.IsTrue(unit.ServerTryTakeIn(Body.gameObject));
            yield return WaitFor(() => StowRegistry.IsStowed(Body.gameObject), "the body is inside", 2f);

            Vector3 top = unit.transform.position + (Vector3.up * 0.9f);
            SubSystems.Get<StructuralDamageSubSystem>().TryApplyStructuralDamage(
                Tiles.QueryService.WorldToTile(unit.transform.position, Tiles.CurrentMap.MapId), 100000f,
                StructuralDamageSource.Console, top, Vector3.up);

            yield return WaitFor(() => unit == null, "the unit is destroyed", 3f);
            yield return WaitFor(() => !StowRegistry.IsStowed(Body.gameObject), "the body is let out", 3f);
            Assert.IsTrue(mop != null && mop.Holder.Kind == HolderKind.None, "The mop survives, in the room");
        }

        // Guards: a blast that takes a disposal unit leaves no loose unit in its place (IStructuralBreak, explosives-destruction §3) · Not cheaper because: the loose unit is a networked spawn made as the real unit breaks
        [UnityTest]
        public IEnumerator BlastedUnit_LeavesNothingBehind()
        {
            ChangesRoom = true;
            DisposalUnit unit = Place(pipes: false, out Vector3 cell);
            yield return Hold(0.3f);

            // Force 60 on the unit's tile alone: well past its integrity, too little for the walls round it.
            SubSystems.Get<StructuralDamageSubSystem>().ResolveBlast(
                Tiles.QueryService.WorldToTile(cell, Tiles.CurrentMap.MapId), 60f, 60f);
            SubSystems.Get<StructuralDamageSubSystem>().FlushBlastDemolition();

            yield return WaitFor(() => unit == null, "the unit is destroyed", 3f);
            Assert.IsEmpty(Object.FindObjectsByType<DisposalConstruct>(FindObjectsSortMode.None), "No loose unit survives the blast");
        }

        /// <summary>
        /// Opening the window again while it is open must not subscribe to the electricity tick twice: the spare
        /// subscription outlived its machine, and a wire panel's threw on every tick after (playtest 2026-12-19).
        /// </summary>
        [UnityTest]
        public IEnumerator ReopenedWindow_HoldsOneTick_AndLetsGoWhenDestroyed()
        {
            ChangesRoom = true;
            DisposalUnit unit = Place(pipes: false, out Vector3 cell);
            yield return Stand(cell);
            DisposalUnitInterfaceController window = unit.GetComponent<DisposalUnitInterfaceController>();

            yield return Use(unit, "OpenMachineInterfaceInteraction");
            yield return Use(unit, "OpenMachineInterfaceInteraction");
            yield return Hold(0.3f);
            Assert.AreEqual(1, TickSubscriptions(window), "One subscription however often it is opened");

            SubSystems.Get<StructuralDamageSubSystem>().TryApplyStructuralDamage(
                Tiles.QueryService.WorldToTile(unit.transform.position, Tiles.CurrentMap.MapId), 100000f,
                StructuralDamageSource.Console, unit.transform.position + (Vector3.up * 0.9f), Vector3.up);
            yield return WaitFor(() => unit == null, "the unit is destroyed", 3f);
            Assert.AreEqual(0, TickSubscriptions(window), "The destroyed window no longer ticks");
        }

        [UnityTest]
        public IEnumerator RiderGetsOutByTrying()
        {
            ChangesRoom = true;
            DisposalUnit unit = Place(pipes: false, out Vector3 cell);
            yield return Stand(cell);
            Assert.IsTrue(unit.ServerTryTakeIn(Body.gameObject));
            yield return WaitFor(() => StowRegistry.IsStowed(Body.gameObject), "the body is inside", 2f);

            SubSystems.Get<DisposalSubSystem>().RequestRiderOut(Body.NetworkObject);
            yield return WaitFor(() => !StowRegistry.IsStowed(Body.gameObject), "trying gets the body out", 2f);
            Assert.IsFalse(unit.Holds(Body.gameObject));
            Assert.Less(Vector3.Distance(Body.transform.position, unit.transform.position), 2f, "Beside the unit");
        }

        [UnityTest]
        public IEnumerator ArmCutOffInside_StaysOff_AndAHeldTorchShinesAgainOutside()
        {
            ChangesRoom = true;
            DisposalUnit unit = Place(pipes: false, out Vector3 cell);
            yield return Stand(cell);
            yield return Console.Expect("spawn FlashlightBlue hand", "spawned in hand");
            Item torch = Held;
            Light lamp = torch.GetComponentInChildren<Light>(true);
            Body.GetComponent<InteractionController>().UseHeldItem();
            yield return WaitFor(() => lamp.enabled, "the held torch shines", 2f);

            Assert.IsTrue(unit.ServerTryTakeIn(Body.gameObject));
            yield return WaitFor(() => StowRegistry.IsStowed(Body.gameObject) && !lamp.enabled, "the torch goes dark inside", 2f);
            BodyZone zone = Inventory.Hands.SelectedHand.Side == HandSide.Left ? BodyZone.RightArm : BodyZone.LeftArm;
            Assert.IsTrue(Body.GetComponent<HumanHealthController>().TrySeverZone(zone, true), "The empty arm comes off");
            yield return Hold(0.3f);

            SubSystems.Get<DisposalSubSystem>().RequestRiderOut(Body.NetworkObject);
            yield return WaitFor(() => !StowRegistry.IsStowed(Body.gameObject), "the body gets out", 2f);
            yield return WaitFor(() => lamp.enabled, "the torch shines again outside", 1f);
            Collider[] severed = Body.GetComponentsInChildren<AnatomyNode>(true)
                .Where(node => node.IsSevered)
                .SelectMany(node => node.GetComponentsInChildren<Collider>(true))
                .ToArray();
            Assert.IsNotEmpty(severed, "The arm has colliders");
            Assert.IsEmpty(severed.Where(part => part.enabled), "The cut-off arm no longer collides");
        }

        [UnityTest]
        public IEnumerator PipeCutAheadOfARider_LetsThemOutAtTheBreak()
        {
            ChangesRoom = true;
            DisposalUnit unit = Place(pipes: true, out Vector3 cell);
            yield return Stand(cell);
            yield return WaitFor(() => unit.Full, "a unit on a pipe starts ready", 3f);
            Assert.IsTrue(unit.ServerTryTakeIn(Body.gameObject));
            yield return WaitFor(() => StowRegistry.IsStowed(Body.gameObject), "the body is inside", 2f);
            unit.ServerSetHandle(true, null);
            // Flushed by hand so the pipe can be cut before the rider has moved: the whole run is a fifth of a second.
            unit.ServerAdvance(DisposalUnitRules.HandleDelaySeconds + DisposalUnitRules.FlushSeconds + 0.5f);
            Assert.IsTrue(StowRegistry.IsInPipe(Body.gameObject), "The rider is in the pipe");

            Tiles.Construction.TryClearTile(cell + (Vector3.right * 2f), TileLayer.Disposal, Direction.North);
            yield return WaitFor(() => !StowRegistry.IsStowed(Body.gameObject), "the rider comes out", 6f);
            Assert.Greater(Body.transform.position.x, cell.x + 0.5f, "thrown out of the break, the way it was going");
        }

        [UnityTest]
        public IEnumerator RideEndsAtTheOutlet_WhichThrowsTheRiderOut()
        {
            ChangesRoom = true;
            DisposalUnit unit = Place(pipes: true, out Vector3 cell);
            Vector3 end = cell + (Vector3.right * (PipeLength - 1));
            Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject((TileObjectSo)Tiles.GetAsset("DisposalOutlet"), end, Direction.South,
                true, false, false, out GameObject outlet), "An outlet goes over the far end");
            yield return Stand(cell);
            yield return WaitFor(() => unit.Full, "a unit on a pipe starts ready", 3f);
            Assert.IsTrue(unit.ServerTryTakeIn(Body.gameObject));
            unit.ServerSetHandle(true, null);
            yield return WaitFor(() => !unit.Flushing && !unit.Holds(Body.gameObject), "the unit flushes", 8f);
            yield return WaitFor(() => !StowRegistry.IsStowed(Body.gameObject), "the outlet throws the rider out", 8f);

            Vector3 out_ = Body.transform.position - outlet.transform.position;
            out_.y = 0f;
            Assert.Less(out_.magnitude, 4f, "A short throw from the outlet");
            Assert.Greater(Vector3.Dot(out_, outlet.transform.forward), 0f, "In front of it");
        }

        [UnityTest]
        public IEnumerator ThrownItemDropsInTheMouth()
        {
            ChangesRoom = true;
            DisposalUnit unit = Place(pipes: false, out Vector3 cell);
            yield return Stand(cell);
            yield return Console.Expect("spawn Mop hand", "spawned in hand");
            Item mop = Held;

            // Three throws in four drop in; twelve misses in a row is not chance.
            for (int attempt = 0; attempt < 12 && !unit.Contents.ContainsItem(mop); attempt++)
            {
                // Out of the mouth first: a mop that bounced can come to rest standing in it, and never enters it again from there.
                ItemLifecycle.ServerReleaseToWorld(mop, cell + (Vector3.back * 2f) + Vector3.up, Quaternion.identity);
                yield return Hold(0.1f);
                ItemLifecycle.ServerReleaseToWorld(mop, unit.transform.position + (Vector3.up * 1.9f), Quaternion.identity);
                mop.ServerLaunch(Vector3.down * 4f, Vector3.zero);
                yield return Hold(1.1f);
            }

            Assert.IsTrue(unit.Contents.ContainsItem(mop), "A throw lands in the unit");
        }

        [UnityTest]
        public IEnumerator TrashBagEmptiesIn_AndStaysInTheHand()
        {
            ChangesRoom = true;
            DisposalUnit unit = Place(pipes: false, out Vector3 cell);
            yield return Stand(cell);
            yield return Console.Expect("spawn TrashBag hand", "spawned in hand");
            Item bag = Held;
            AttachedContainer inside = bag.GetComponent<TrashBag>().Contents;
            yield return Console.Expect("spawn Wrench", "spawned");
            Item rubbish = Object.FindObjectsByType<Item>(FindObjectsSortMode.None)
                .First(item => item != bag && item.Container == null && item.name.StartsWith("Wrench"));
            Assert.IsTrue(inside.AddItem(rubbish), "A wrench fits the bag");

            yield return Use(unit, "DisposalDropInInteraction");
            yield return WaitFor(() => unit.Contents.ContainsItem(rubbish), "the bag empties in", 3f);
            Assert.AreSame(bag, Held);
            Assert.AreEqual(0, inside.ItemCount);
        }

        [UnityTest]
        public IEnumerator TrashBag_GathersOnAFloorClick_AndIsNeverPutDown()
        {
            ChangesRoom = true;
            Teleport(Body, new Vector3(1f, Body.transform.position.y, 0f));
            yield return Hold(0.5f);
            yield return Console.Expect("spawn TrashBag hand", "spawned in hand");
            Item bag = Held;
            AttachedContainer inside = bag.GetComponent<TrashBag>().Contents;
            Vector3 feet = Body.transform.position;
            Vector3 tile = new(Mathf.Round(feet.x) + 1f, 0f, Mathf.Round(feet.z));
            Assert.IsTrue(Physics.Raycast(tile + Vector3.up, Vector3.down, out RaycastHit floor, 2f, ~LayerMask.GetMask("Items", "Characters", "BodyParts"),
                QueryTriggerInteraction.Ignore));
            GameObject ground = floor.collider.GetComponentInParent<PlacedTileObject>().gameObject;
            InteractionController controller = Body.GetComponent<InteractionController>();

            Assert.AreEqual("CollectInteraction", controller.ClickForTesting(ground, floor.point), "The floor click is the bag's, not Drop");
            Assert.IsNull(controller.RunInteractionForTesting(ground, floor.point, "CollectInteraction", IntentType.Help));
            yield return Hold(1.5f);
            Assert.AreSame(bag, Held, "A click on bare floor leaves the bag in the hand");

            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            Item near = items.SpawnItem(SS3D.Data.Generated.Items.Wrench, floor.point + new Vector3(0.2f, 0.1f, 0.2f), Quaternion.identity);
            Item far = items.SpawnItem(SS3D.Data.Generated.Items.Wirecutters, floor.point + new Vector3(-0.2f, 0.1f, -0.2f), Quaternion.identity);
            yield return Hold(0.7f);
            Assert.IsNull(controller.RunInteractionForTesting(ground, floor.point, "CollectInteraction", IntentType.Help));
            yield return WaitFor(() => inside.ContainsItem(near) && inside.ContainsItem(far), "the tile's items are in the bag", 4f);
            Assert.AreSame(bag, Held);
        }

        [UnityTest]
        public IEnumerator TrashBag_SaysWhyItTookNothing()
        {
            ChangesRoom = true;
            Teleport(Body, new Vector3(1f, Body.transform.position.y, 0f));
            yield return Hold(0.5f);
            yield return Console.Expect("spawn TrashBag hand", "spawned in hand");
            AttachedContainer inside = Held.GetComponent<TrashBag>().Contents;
            Vector3 tile = new(2f, 0f, 0f);
            Assert.IsTrue(Physics.Raycast(tile + Vector3.up, Vector3.down, out RaycastHit floor, 2f, ~LayerMask.GetMask("Items", "Characters", "BodyParts"),
                QueryTriggerInteraction.Ignore));
            GameObject ground = floor.collider.GetComponentInParent<PlacedTileObject>().gameObject;
            InteractionController controller = Body.GetComponent<InteractionController>();
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            string warning = null;
            void Record(string text) => warning = text;
            ActionMessageSubSystem messages = SubSystems.Get<ActionMessageSubSystem>();
            IEnumerator Expect(string words)
            {
                warning = null;
                Assert.IsNull(controller.RunInteractionForTesting(ground, floor.point, "CollectInteraction", IntentType.Help));
                yield return WaitFor(() => warning != null, $"it warns '{words}'", 4f);
                StringAssert.Contains(words, warning);
                yield return Hold(0.3f);
            }

            messages.ClientWarningReceived += Record;
            try
            {
                yield return Expect("nothing there");

                Item big = items.SpawnItem(SS3D.Data.Generated.Items.Mop, floor.point + new Vector3(0f, 0.1f, 0f), Quaternion.Euler(0f, 0f, 90f));
                yield return Hold(0.8f);
                yield return Expect("too big");
                big.Delete();

                while (inside.ItemCount < inside.Size.x * inside.Size.y)
                {
                    Assert.IsTrue(inside.AddItem(items.SpawnItem(SS3D.Data.Generated.Items.Wrench, Body.transform.position, Quaternion.identity)));
                }

                items.SpawnItem(SS3D.Data.Generated.Items.Wirecutters, floor.point + new Vector3(0f, 0.1f, 0f), Quaternion.identity);
                yield return Hold(0.8f);
                yield return Expect("no room");
            }
            finally
            {
                messages.ClientWarningReceived -= Record;
            }
        }

        [UnityTest]
        public IEnumerator TrashBag_IsStoredFromTheMenu_ButNotByAClick()
        {
            ChangesRoom = true;
            Teleport(Body, new Vector3(1f, Body.transform.position.y, 0f));
            yield return Hold(0.5f);
            Vector3 feet = Body.transform.position;
            Item pack = SubSystems.Get<ItemSubSystem>().SpawnItem(SS3D.Data.Generated.Items.Backpack,
                new Vector3(Mathf.Round(feet.x) + 1f, feet.y + 0.2f, Mathf.Round(feet.z)), Quaternion.identity);
            yield return Hold(1f);
            Assert.IsTrue(ItemStorage.TryGetStorageOn(pack, out AttachedContainer inside));
            InteractionController controller = Body.GetComponent<InteractionController>();
            string Click() => controller.ClickForTesting(pack.gameObject, pack.transform.position);

            // An ordinary item still goes in with a click.
            yield return Console.Expect("spawn Wrench hand", "spawned in hand");
            StringAssert.StartsWith("Store:", Click());
            Assert.IsTrue(ItemStorage.TryFindStoreTarget(Inventory, Held, pack, out _, out _), "On the HUD too");
            Held.Delete();
            yield return WaitFor(() => Held == null, "the hand is empty", 2f);

            yield return Console.Expect("spawn TrashBag hand", "spawned in hand");
            Item bag = Held;
            StringAssert.StartsWith("View:", Click(), "A click opens the backpack instead");
            Assert.IsFalse(ItemStorage.TryFindStoreTarget(Inventory, bag, pack, out _, out _), "Nor by a click on the HUD");

            // The HUD's right-click menu acts for the hand.
            InteractionEvent byHand = new(Inventory.Hands.SelectedHand, null, Inventory.Hands.SelectedHand.transform.position, Vector3.up);
            Assert.IsTrue(InteractionDiscovery.InHandEntries(byHand, pack.gameObject, null, false, IntentType.Help)
                .Any(entry => entry.Interaction is StoreInteraction), "The HUD's menu offers it");

            Assert.IsNull(controller.RunInteractionForTesting(pack.gameObject, pack.transform.position, "StoreInteraction", IntentType.Help));
            yield return WaitFor(() => inside.ContainsItem(bag), "the menu puts it in", 4f);
        }

        [UnityTest]
        public IEnumerator ItemDraggedOffTheHudOntoTheUnitGoesIn()
        {
            ChangesRoom = true;
            DisposalUnit unit = Place(pipes: false, out Vector3 cell);
            yield return Stand(cell);
            yield return Console.Expect("spawn Mop hand", "spawned in hand");
            Item mop = Held;

            Collider shell = unit.GetComponentsInChildren<Collider>().First(collider => !collider.isTrigger);
            Vector3 point = shell.ClosestPoint(Body.transform.position + (Vector3.up * 1.2f));
            Inventory.ClientPlaceItemInWorld(mop, point, Vector3.back);

            yield return WaitFor(() => unit.Contents.ContainsItem(mop), "the drag puts it in", 4f);
        }

        /// <summary>A unit on the first free cell of the main room with room for its pipe to the east.</summary>
        private static DisposalUnit Place(bool pipes, out Vector3 cell)
        {
            TileObjectSo unit = (TileObjectSo)Tiles.GetAsset("DisposalBin");
            TileObjectSo pipe = (TileObjectSo)Tiles.GetAsset("DisposalPipes");
            Assert.IsNotNull(unit);
            Assert.IsNotNull(pipe);
            RectInt room = ScenarioAtmos.MainRoom;
            for (int z = room.yMax - 1; z > room.yMin; z--)
            {
                for (int x = room.xMin; x <= room.xMax - PipeLength; x++)
                {
                    cell = new Vector3(x, 0f, z);
                    for (int i = 0; pipes && i < PipeLength; i++)
                    {
                        Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject(pipe, cell + (Vector3.right * i), Direction.East, true, false,
                            false, out _), "A pipe goes down");
                    }

                    if (Tiles.CurrentMap.PlaceTileObject(unit, cell, Direction.South, true, false, false, out GameObject placed))
                    {
                        return placed.GetComponent<DisposalUnit>();
                    }

                    Assert.IsFalse(pipes, "The first cell of the main room takes a unit");
                }
            }

            Assert.Fail("No free cell for a disposal unit");
            cell = default;
            return null;
        }

        /// <summary>South of the unit, in reach.</summary>
        private IEnumerator Stand(Vector3 cell)
        {
            Teleport(Body, new Vector3(cell.x, Body.transform.position.y, cell.z - 1f));
            yield return Hold(0.5f);
        }

        private string Run(DisposalUnit unit, string verb) =>
            Body.GetComponent<InteractionController>().RunInteractionForTesting(unit.gameObject,
                unit.transform.position + (Vector3.up * 0.8f), verb, IntentType.Help);

        /// <summary>What the unit offers right now, in order.</summary>
        private string Verbs(DisposalUnit unit)
        {
            string answer = Run(unit, "none");
            return answer.Substring(answer.IndexOf("viable: ", System.StringComparison.Ordinal) + "viable: ".Length);
        }

        /// <summary>How many of the electricity tick's handlers belong to <paramref name="window"/>.</summary>
        private static int TickSubscriptions(MachineInterfaceBehaviour window)
        {
            FieldInfo field = typeof(ElectricitySubSystem).GetField(nameof(ElectricitySubSystem.OnTick),
                BindingFlags.Instance | BindingFlags.NonPublic);
            System.Delegate handlers = (System.Delegate)field.GetValue(SubSystems.Get<ElectricitySubSystem>());
            return handlers == null ? 0 : handlers.GetInvocationList().Count(h => ReferenceEquals(h.Target, window));
        }

        private IEnumerator Use(DisposalUnit unit, string verb)
        {
            string refusal = Run(unit, verb);
            Assert.IsNull(refusal, refusal);
            yield return null;
        }
    }
}
