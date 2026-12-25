using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.Systems.Vehicles;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a janicart needs its key to drive, fits through an airlock its rider can open, brakes and lets its rider off with the run key, stops at a person, and loses its rider to a shove (VehicleStep, RiddenVehicle, VehicleIgnition; cleaning.md §4a)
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
            Item key = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.JanicartKey, Body.transform.position, Quaternion.identity);
            cart.GetComponent<VehicleIgnition>().ServerInsert(key, null);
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

        private static Vector3 Flat(Vector3 point) => new(point.x, 0f, point.z);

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
