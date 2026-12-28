using System.Collections;
using System.Linq;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture;
using SS3D.Systems.Gravity;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.Systems.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a janicart needs its key to drive, is hit by shots while ridden, throws its rider on lube, fits through an airlock its rider can open, brakes and lets its rider off with the run key, stops at a person, loses its rider to a shove, cleans the way with a buffer but leaves water, bags what lies there with a vacuum until the bag is full, leaves a wet doorway beside its way wet, takes its key, bag and upgrade along when broken, drifts without gravity as far as its rider has room, and isn't pushed or slid from under one (VehicleStep, RiddenVehicle, VehicleIgnition, Janicart; cleaning.md §4a)
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Access)]
    public class JanicartScenarios : ScenarioFixture
    {
        private static readonly Key[] MoveKeys = { Key.W, Key.D, Key.S, Key.A };

        private Keyboard _keyboard;

        [UnityTest]
        public IEnumerator WithItsKey_ItDrivesThroughTheAirlock_AndSpaceLetsTheRiderOff()
        {
            AirLockOpener door = Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None).Single();
            yield return WaitFor(() => door.IsPowered, "the door's APC powers it");
            yield return Console.Expect("accessgrant me Security", "Granted"); // Its job is a random one, and not every job may pass.
            float side = Mathf.Sign(ScenarioAtmos.MainRoom.center.x - door.transform.position.x);
            Vector3 through = Vector3.left * side;

            // A little beside the doorway's middle, as nobody lines it up exactly.
            RiddenVehicle cart = PlaceCart(new Vector3(door.transform.position.x + (3f * side), 0f, door.transform.position.z), through);
            cart.transform.position += Vector3.forward * 0.1f;
            yield return Ride(cart);

            Vector3 parked = cart.transform.position;
            Steer(through);
            yield return Hold(1f);
            Assert.Less(Vector3.Distance(parked, cart.transform.position), 0.05f, "Without its key it stays where it is");
            Release();

            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            Item key = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.JanicartKey, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(key), "The key goes in the hand");
            yield return Run(cart, "InsertKeyInteraction");
            yield return WaitFor(() => cart.MayDrive && hand.IsEmpty(), "the key is in the cart");

            Steer(through);
            yield return WaitFor(() => (cart.transform.position.x - door.transform.position.x) * side < -0.9f, "it drives through the airlock", 8f);
            Assert.Less(Vector3.Distance(Flat(Body.transform.position), Flat(cart.transform.position)), 0.05f, "The cart goes where its rider goes");

            Press(Key.Space);
            yield return WaitFor(() => cart.Phase == SeatPhase.Empty, "the held run key brakes and lets the rider off");
            Release();
            Vector3 left = cart.transform.position;
            yield return Hold(0.5f);
            Assert.Less(Vector3.Distance(left, cart.transform.position), 0.05f, "It stays where it was left");
            Assert.IsTrue(cart.MayDrive, "The key stays in it");
        }

        [UnityTest]
        public IEnumerator ItStopsAtAPerson_WhoCanKnockTheRiderOff()
        {
            Vector3 middle = new(0f, 0f, -1f);
            RiddenVehicle cart = PlaceCart(middle + Vector3.left, Vector3.right);
            PutKeyIn(cart);
            Entity person = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
                new Vector3(middle.x + 1.5f, Body.transform.position.y, middle.z), Quaternion.identity);
            yield return Ride(cart);

            // A dummy's movement is off, and everyone passes through it; with it on it stands like a person.
            Object.Destroy(person.GetComponent<CombatDummyBootstrap>());
            yield return null;
            person.GetComponent<HumanoidLivingController>().enabled = true;
            Vector3 stood = person.transform.position;

            Steer(Vector3.right);
            yield return Hold(2f);
            float gap = Vector3.Distance(Flat(cart.transform.position), Flat(person.transform.position));
            Assert.That(gap, Is.InRange(cart.Profile.StopDistance - 0.1f, cart.Profile.StopDistance + 0.2f), "It stops in front of them");
            Assert.Less(Vector3.Distance(stood, person.transform.position), 0.1f, "and doesn't push them along");

            // From behind, toward the cart: they still come down beside it, not on it.
            Transform behind = new GameObject("ShovedFrom").transform;
            behind.position = Body.transform.position - (cart.transform.forward * 2f);
            cart.ServerShove(behind, cart.transform.forward);
            Object.DestroyImmediate(behind.gameObject);
            yield return WaitFor(() => cart.Phase == SeatPhase.Empty, "a shove knocks the rider off");
            Vector3 left = cart.transform.position;
            yield return Hold(1f);
            Assert.Less(Vector3.Distance(left, cart.transform.position), 0.05f, "With no rider it doesn't drive on");
            Assert.Less(Body.transform.position.y, stood.y + 0.2f, "The rider lies on the floor, not on the cart");
        }

        [UnityTest]
        public IEnumerator TheBufferCleansTheWay_AndTheVacuumBagsWhatLiesOnIt()
        {
            Vector3 start = new(-1f, 0f, -1f);
            RiddenVehicle cart = PlaceCart(start, Vector3.right);
            Janicart janicart = cart.GetComponent<Janicart>();
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            FloorLiquidSubSystem liquids = SubSystems.Get<FloorLiquidSubSystem>();
            PutKeyIn(cart);
            yield return Ride(cart);

            // From the footplates: the buffer in, over blood and over water.
            Vector3 blood = start + Vector3.right;
            Vector3 water = start + (Vector3.right * 2f);
            Spill(liquids, CoreReagents.Blood, blood);
            Spill(liquids, CoreReagents.Water, water);
            Item buffer = Give(items, Items.JanicartBuffer);
            yield return Run(cart, "FitOnJanicartInteraction");
            yield return WaitFor(() => janicart.Upgrade != null, "the buffer goes in");
            yield return DriveTo(cart, start.x + 2.6f, Vector3.right);
            Assert.AreEqual(0f, liquids.ServerLitresAt(blood + Vector3.up), "The buffer takes a pool of blood");
            Assert.IsFalse(liquids.ServerTryFilm(blood + Vector3.up, out _), "and leaves the floor dry");
            Assert.Greater(liquids.ServerLitresAt(water + Vector3.up), 0.1f, "A wet floor stays wet");

            // The screwdriver has it out into the other hand.
            Give(items, Items.ScrewdriverBlue);
            yield return Run(cart, "RemoveUpgradeInteraction");
            yield return WaitFor(() => janicart.Upgrade == null, "the buffer comes out");
            Assert.IsTrue(Body.GetComponent<Hands>().PlayerHands.Any(hand => hand.ItemInHand == buffer), "into the free hand");
            EmptyHands(Body);

            // The vacuum does nothing without a bag, then fills it and no more.
            Give(items, Items.JanicartVacuum);
            yield return Run(cart, "FitOnJanicartInteraction");
            Item[] shards = Enumerable.Range(0, 3).Select(at => items.SpawnItem(Items.GlassShard,
                start + new Vector3(1f, 0.1f, (at - 1) * 0.15f), Quaternion.identity)).ToArray();
            SetBack(start);
            yield return DriveTo(cart, start.x + 2.6f, Vector3.right);
            SetBack(start);
            Assert.IsTrue(shards.All(shard => shard.Container == null), "No bag, no vacuuming");

            Item bag = Give(items, Items.TrashBag);
            yield return Run(cart, "FitOnJanicartInteraction");
            yield return WaitFor(() => janicart.Bag != null, "the bag goes on the hook");
            AttachedContainer inside = janicart.Bag.Contents;
            int room = inside.Size.x * inside.Size.y;
            while (inside.ItemCount < room - 2)
            {
                inside.AddItem(items.SpawnItem(Items.GlassShard, Body.transform.position, Quaternion.identity));
            }

            yield return DriveTo(cart, start.x + 2.6f, Vector3.right);
            Assert.AreEqual(room, inside.ItemCount, "It stops at a full bag");
            Assert.AreEqual(1, shards.Count(shard => shard.Container == null), "and leaves the rest");

            Item vacuum = janicart.Upgrade.GetComponent<Item>();
            cart.GetComponent<NetworkObject>().Despawn();
            yield return WaitFor(() => (bag == null || !bag.IsSpawned) && (vacuum == null || !vacuum.IsSpawned), "both go with the cart");
        }

        [UnityTest]
        public IEnumerator Ridden_ItTakesShots_AndLubeThrowsTheRiderOff()
        {
            Vector3 start = new(-1f, 0f, -1f);
            RiddenVehicle cart = PlaceCart(start, Vector3.right);
            PutKeyIn(cart);
            yield return Ride(cart);

            // From in front, at its middle: the cart takes it, but not a shot of its own rider's.
            Bounds body = cart.GetComponentInChildren<Collider>().bounds;
            Ray shot = new(body.center + (Vector3.right * 1.5f), Vector3.left);
            Assert.IsTrue(RangedStructuralHitResolver.TryResolve(shot, 2f, null, out TileCoord hit, out _, out _), "A shot meets the ridden cart");
            Assert.AreEqual(cart.GetComponent<PlacedTileObject>().WorldOrigin, hit.Grid);
            Assert.AreSame(cart.transform, SeatRegistry.VehicleOf(Body.gameObject));
            Assert.IsFalse(RangedStructuralHitResolver.TryResolveRidden(shot, 2f, cart.transform, out _, out _, out _), "Its rider shoots over it");

            Vector3 lube = start + (Vector3.right * 2f);
            Assert.IsTrue(SubSystems.Get<FloorLiquidSubSystem>().Moves.Pour(lube + (Vector3.up * 0.1f), MatterSite.External(MatterAccount.Admin), SubstancesSubSystem.IndexOf("lube"), 0.4f));
            Steer(Vector3.right);
            yield return WaitFor(() => cart.Phase == SeatPhase.Empty, "lube throws the rider off", 6f);
            Release();
            yield return Hold(1f);
            Assert.Less(Body.transform.position.y, 0.5f, "They lie on the floor, not on the cart");
        }

        [UnityTest]
        public IEnumerator BrokenByDamage_ItTakesItsKeyBagAndUpgradeAlong()
        {
            Vector3 start = new(0f, 0f, -1f);
            RiddenVehicle cart = PlaceCart(start, Vector3.right);
            Janicart janicart = cart.GetComponent<Janicart>();
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            PutKeyIn(cart);
            Item key = cart.GetComponent<VehicleIgnition>().Key;
            Item bag = Give(items, Items.TrashBag);
            janicart.ServerFit(bag, null);
            Item buffer = Give(items, Items.JanicartBuffer);
            janicart.ServerFit(buffer, null);
            Item trash = items.SpawnItem(Items.GlassShard, start + Vector3.up, Quaternion.identity);
            Assert.IsTrue(janicart.Bag.Contents.AddItem(trash), "There is something in the bag");
            Assert.IsNotNull(janicart.Upgrade, "The buffer is in");

            TileCoord at = SubSystems.Get<TileSubSystem>().QueryService.WorldToTile(cart.transform.position);
            Assert.IsTrue(SubSystems.Get<StructuralDamageSubSystem>().TryApplyStructuralDamage(at, 10000f, StructuralDamageSource.Console));
            yield return WaitFor(() => cart == null || !cart.IsSpawned, "the cart breaks");
            yield return WaitFor(() => IsGone(key) && IsGone(bag) && IsGone(trash) && IsGone(buffer), "its key, bag and upgrade go with it");
        }

        [UnityTest]
        public IEnumerator WhenABlastTakesTheFloorUnderIt_ItsKeyAndBagGoToo()
        {
            Vector3 start = new(0f, 0f, -1f);
            RiddenVehicle cart = PlaceCart(start, Vector3.right);
            PutKeyIn(cart);
            Item key = cart.GetComponent<VehicleIgnition>().Key;
            Item bag = Give(SubSystems.Get<ItemSubSystem>(), Items.TrashBag);
            cart.GetComponent<Janicart>().ServerFit(bag, null);
            Assert.IsNotNull(bag.Container, "The bag hangs on the hook");

            // Too weak to destroy what lies loose, so only the cart's going takes them.
            const float force = 60f;
            Assert.Less(force, BlastLooseItems.DestroyForce);
            TileCoord at = SubSystems.Get<TileSubSystem>().QueryService.WorldToTile(cart.transform.position);
            StructuralDamageService damage = (StructuralDamageService)SubSystems.Get<StructuralDamageSubSystem>().Service;
            for (int blast = 0; blast < 40 && cart != null && cart.IsSpawned; blast++)
            {
                damage.ApplyBlastFloorDamage(at, force);
                yield return null;
            }

            Assert.IsTrue(cart == null || !cart.IsSpawned, "The cart goes with its floor");
            yield return WaitFor(() => IsGone(key) && IsGone(bag), "its key and bag go with it");
        }

        [UnityTest]
        public IEnumerator BesideAWetDoorway_TheBufferLeavesItWet_ButTakesBloodThere()
        {
            AirLockOpener airlock = Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None).Single();
            Vector3 door = airlock.transform.position;
            FloorLiquidSubSystem liquids = SubSystems.Get<FloorLiquidSubSystem>();
            Vector3 beside = door + (Vector3.right * Mathf.Sign(ScenarioAtmos.MainRoom.center.x - door.x)) + Vector3.up;
            ChangesRoom = true;
            yield return WaitFor(() => airlock.IsPowered, "the door's APC powers it");
            Assert.IsTrue(airlock.ServerDebugHoldOpen(), "Shut, a doorway holds no liquid");
            yield return Hold(1f);

            Spill(liquids, CoreReagents.Water, door);
            Assert.Greater(liquids.ServerLitresAt(door + Vector3.up), 0.1f, "The doorway is wet");
            Assert.IsTrue(FloorBuffing.ServerBuff(liquids, beside));
            Assert.Greater(liquids.ServerLitresAt(door + Vector3.up), 0.1f, "The buffer leaves the doorway wet");

            Assert.IsTrue(liquids.ServerMop(beside, 0f, null, 0f));
            Assert.AreEqual(0f, liquids.ServerLitresAt(door + Vector3.up), "A mop dries it");
            Spill(liquids, CoreReagents.Blood, door);
            Assert.IsTrue(FloorBuffing.ServerBuff(liquids, beside));
            Assert.AreEqual(0f, liquids.ServerLitresAt(door + Vector3.up), "The buffer takes the blood there");
        }

        [UnityTest]
        public IEnumerator WithoutGravity_ItDriftsAsFarAsItsRiderHasRoom_AndDoesntDrive()
        {
            Vector3 start = new(-1f, 0f, -1f);
            RiddenVehicle cart = PlaceCart(start, Vector3.right);
            PutKeyIn(cart);
            yield return Ride(cart);
            GravitySubSystem gravity = SubSystems.Get<GravitySubSystem>();
            HumanoidBodyStateMachine state = Body.GetComponent<HumanoidBodyStateMachine>();
            try
            {
                Steer(Vector3.right);
                yield return WaitFor(() => cart.transform.position.x > start.x + 0.6f, "it drives");
                gravity.ServerSetGravity(false);
                yield return WaitFor(() => state.Snapshot.IsFloating, "cart and rider float");
                Release();
                float from = cart.transform.position.x;
                yield return Hold(2f);
                Transform hips = Body.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Hips);
                float lowest = float.MaxValue;
                float highest = float.MinValue;
                for (float elapsed = 0f; elapsed < 2f; elapsed += Time.deltaTime)
                {
                    yield return null; // The bones still hold the pose the last frame drew; batch mode never reaches WaitForEndOfFrame.
                    lowest = Mathf.Min(lowest, hips.position.y);
                    highest = Mathf.Max(highest, hips.position.y);
                }

                Assert.Less(highest - lowest, 0.03f, "The rider stands on it and doesn't bob");
                Vector3 stopped = cart.transform.position;
                Assert.Greater(stopped.x, from + 0.3f, "It drifts on");
                Assert.AreEqual(SeatPhase.Seated, cart.Phase, "with its rider aboard");
                Assert.AreEqual(0, cart.Room.Blocked(stopped, cart.transform.eulerAngles.y), "No part of it or its rider is in the wall");

                Steer(Vector3.left);
                yield return Hold(1f);
                Assert.Less(Vector3.Distance(stopped, cart.transform.position), 0.05f, "Nobody drives it without gravity");
                Release();
            }
            finally
            {
                gravity.ServerSetGravity(true);
            }

            yield return WaitFor(() => !state.Snapshot.IsFloating, "gravity puts it down");
            Steer(Vector3.left);
            float back = cart.transform.position.x;
            yield return WaitFor(() => Mathf.Abs(cart.transform.position.x - back) > 0.2f, "and it drives again", 6f);
        }

        [UnityTest]
        public IEnumerator WithARiderWhoLeftTheGame_NoPushMovesIt_NorASlideItHad()
        {
            Vector3 start = new(0f, 0f, -1f);
            RiddenVehicle cart = PlaceCart(start, Vector3.right);
            Entity rider = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
                new Vector3(start.x - 1f, Body.transform.position.y, start.z), Quaternion.LookRotation(Vector3.right));
            yield return Hold(0.4f);

            Draggable draggable = cart.GetComponent<Draggable>();
            Assert.IsTrue(draggable.ServerPushSlide(Vector3.right, 1f, 3f), "A shove slides the empty cart");
            rider.GetComponent<HumanoidBodyStateMachine>().ServerTrySit(cart);
            Assert.IsFalse(draggable.ServerSliding, "Getting on ends the slide");
            Vector3 at = cart.transform.position;
            yield return WaitFor(() => cart.Phase == SeatPhase.Seated && cart.Sitter == rider.gameObject, "they get on");
            Assert.Less(Vector3.Distance(at, cart.transform.position), 0.05f, "It stood still meanwhile");

            rider.GetComponent<HumanoidLivingController>().ServerShove(Vector3.right * 4f);
            yield return Hold(1f);
            Assert.AreEqual(SeatPhase.Seated, cart.Phase);
            Assert.Less(Vector3.Distance(at, cart.transform.position), 0.05f, "A blast's push doesn't move a ridden cart");
        }

        [SetUp]
        public void AddKeyboard()
        {
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            _keyboard = InputSystem.AddDevice<Keyboard>("JanicartScenarioKeyboard");
        }

        [TearDown]
        public void RemoveKeyboard()
        {
            if (_keyboard != null && _keyboard.added)
            {
                Release();
                InputSystem.RemoveDevice(_keyboard);
            }
        }

        private static bool IsGone(Item item) => item == null || !item.IsSpawned;

        private static Vector3 Flat(Vector3 point) => new(point.x, 0f, point.z);

        // The room is five tiles wide: a cart against its wall has no room for a rider.
        private RiddenVehicle PlaceCart(Vector3 cell, Vector3 facing)
        {
            ChangesRoom = true;
            EmptyHands(Body);
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            PlaceResult placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset("Janicart"), cell,
                facing.x > 0f ? Direction.East : Direction.West, replaceExisting: false);
            Assert.IsTrue(placed.Success, "The cart can be placed at " + cell);
            return placed.Instance.GetComponent<RiddenVehicle>();
        }

        /// <summary>The rider and their cart, facing right again: the room is too small to turn round in and come back the same way.</summary>
        private void SetBack(Vector3 start) =>
            BodyMover.ServerTeleport(Body.gameObject, new Vector3(start.x, Body.transform.position.y, start.z), Quaternion.LookRotation(Vector3.right));

        /// <summary>From a hand, as a key only goes in from one.</summary>
        private void PutKeyIn(RiddenVehicle cart)
        {
            cart.GetComponent<VehicleIgnition>().ServerInsert(Give(SubSystems.Get<ItemSubSystem>(), Items.JanicartKey), null);
            Assert.IsTrue(cart.MayDrive, "The key is in the cart");
        }

        private static void Spill(FloorLiquidSubSystem liquids, ushort reagent, Vector3 cell)
        {
            Assert.IsTrue(liquids.Moves.Pour(cell + (Vector3.up * 0.1f), MatterSite.External(MatterAccount.Admin), reagent, 0.4f));
        }

        private Item Give(ItemSubSystem items, string id)
        {
            EmptyHands(Body);
            Item item = items.SpawnItem(id, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(Body.GetComponent<Hands>().SelectedHand.Container.AddItem(item));
            return item;
        }

        private IEnumerator DriveTo(RiddenVehicle cart, float x, Vector3 way)
        {
            Steer(way);
            yield return WaitFor(() => (cart.transform.position.x - x) * way.x > 0f, "it drives there", 6f);
            Release();
            yield return Hold(0.6f);
        }

        private IEnumerator Ride(RiddenVehicle cart)
        {
            Vector3 behind = cart.transform.position - (cart.transform.forward * 1.1f);
            Teleport(Body, new Vector3(behind.x, Body.transform.position.y, behind.z));
            yield return Hold(0.4f);
            yield return Run(cart, "RideInteraction");
            yield return WaitFor(() => cart.Phase == SeatPhase.Seated && cart.Sitter == Body.gameObject, "the body gets on");
        }

        private IEnumerator Run(RiddenVehicle cart, string interaction)
        {
            string refusal = null;
            for (float waited = 0f; waited < 3f; waited += Time.deltaTime)
            {
                refusal = Body.GetComponent<InteractionController>().RunInteractionForTesting(cart.gameObject,
                    cart.transform.position + (Vector3.up * 0.7f), interaction, IntentType.Help);
                if (refusal == null)
                {
                    yield break;
                }

                yield return null;
            }

            Assert.Fail(refusal);
        }

        /// <summary>Holds whichever move key points nearest to <paramref name="way"/> as the camera looks now.</summary>
        private void Steer(Vector3 way)
        {
            float view = Camera.main.transform.eulerAngles.y;
            float wanted = Mathf.Repeat(Quaternion.LookRotation(way).eulerAngles.y - view, 360f);
            Press(MoveKeys[Mathf.RoundToInt(wanted / 90f) % MoveKeys.Length]);
        }

        private void Press(Key key) => InputSystem.QueueStateEvent(_keyboard, new KeyboardState(key));

        private void Release() => InputSystem.QueueStateEvent(_keyboard, new KeyboardState());
    }
}
