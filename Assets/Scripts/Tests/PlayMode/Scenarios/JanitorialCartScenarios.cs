using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Cargo;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Interactions.UI;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a click puts each of the Janitor's tools in its place on the cart and an empty hand takes the one it clicks, a mop clicked on the bucket is wetted instead, cleaner foam takes the blood and dirt off people, what they hold and what lies in it, and a primed grenade bursts into it once · Not cheaper because: which of a tool's verbs a click runs, the hand-over and what shows on the cart come from the live prefabs on a server, and the foam finds who stands in it by their colliders
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Reach)]
    public class JanitorialCartScenarios : ScenarioFixture
    {
        private static readonly Vector3 CartCell = new(2f, 0f, 0f);
        private static readonly int BloodId = Shader.PropertyToID("_SS3DBlood");

        private Hand Hand => Body.GetComponent<Hands>().SelectedHand;

        [UnityTest]
        public IEnumerator Cart_TakesEachTool_WetsAMop_AndGivesThemBack()
        {
            JanitorialCart cart = PlaceCart();
            Vector3 frame = cart.transform.TransformPoint(new Vector3(0f, 0.65f, -0.2f));
            yield return Reach(frame);

            // A mop on the bucket is wetted, on the rest it is put away.
            Item mop = PutInHand(Items.Mop);
            Vector3 bucket = cart.transform.TransformPoint(new Vector3(0f, 0.7f, 0.6f));
            cart.Bucket.Add(MatterAccount.Admin, CoreReagents.Water, 5000f);
            yield return Reach(bucket);
            yield return Click(cart.gameObject, bucket, "WetMopInteraction");
            yield return WaitFor(() => !mop.GetComponent<SubstanceContainer>().IsEmpty, "the mop is wetted in the cart's bucket");
            MaterialPropertyBlock water = new();
            cart.GetComponentsInChildren<MeshRenderer>().First(mesh => mesh.name == "Water").GetPropertyBlock(water);
            Assert.Greater(water.GetVector("_FillCentre").z, 0.5f, "its water leans about the bucket's middle, not the cart's");
            Assert.AreSame(mop, Hand.ItemInHand, "and stays in the hand");
            yield return Reach(frame);
            yield return Click(cart.gameObject, frame, "StoreOnCartInteraction");
            yield return WaitFor(() => cart.Carried.Contains(mop) && Hand.IsEmpty(), "the mop is put on the cart");

            // The only thing on it comes back with a click on the cart.
            yield return Click(cart.gameObject, frame, "TakeFromCartInteraction");
            yield return WaitFor(() => Hand.ItemInHand == mop, "the mop comes back");
            yield return Click(cart.gameObject, frame, "StoreOnCartInteraction");
            yield return WaitFor(() => Hand.IsEmpty(), "and goes on again");

            foreach (string id in new[] { Items.PushBroom, Items.TrashBag, Items.SpaceCleaner, Items.LightReplacer, Items.WetFloorSign, Items.WetFloorSign,
                         Items.WetFloorSign, Items.WetFloorSign })
            {
                Item tool = PutInHand(id);
                yield return Click(cart.gameObject, frame, "StoreOnCartInteraction");
                yield return WaitFor(() => cart.Carried.Contains(tool), tool.name + " is put on the cart");
                Assert.IsTrue(tool.GetComponentInChildren<Renderer>().enabled, tool.name + " shows on it");
            }

            Assert.AreEqual(9, cart.Carried.Count());

            // No room for a fifth sign: it stays in the hand.
            Item fifth = PutInHand(Items.WetFloorSign);
            Mesh open = fifth.GetComponent<MeshFilter>().sharedMesh;
            yield return Click(cart.gameObject, frame, "StoreOnCartInteraction");
            yield return Hold(0.3f);
            Assert.AreSame(fifth, Hand.ItemInHand, "The rack is full");
            fifth.Delete();
            yield return WaitFor(() => Hand.IsEmpty(), "the hand is empty");

            // Of several, a click on one takes that one, unfolded again.
            Item sign = cart.Carried.Last(item => item.Asset.Id == Items.WetFloorSign);
            Assert.AreNotSame(open, sign.GetComponent<MeshFilter>().sharedMesh, "A sign hangs folded");
            yield return Click(sign.gameObject, sign.transform.position, "PickupInteraction");
            yield return WaitFor(() => Hand.ItemInHand == sign, "a click on a sign takes it");
            Assert.AreSame(open, sign.GetComponent<MeshFilter>().sharedMesh, "In the hand it is open");

            // Anything else small goes in the cart's bag, and a crowbar empties the bucket on the floor.
            PutInHand(Items.Crowbar);
            yield return Run(cart.gameObject, frame, "DumpCartInteraction");
            yield return WaitFor(() => cart.Bucket.IsEmpty, "the bucket is dumped", 8f);
            Item wrench = PutInHand(Items.Wrench);
            yield return Run(cart.gameObject, frame, "PutInCartBagInteraction");
            yield return WaitFor(() => cart.Bag.Contents.Items.Contains(wrench), "the wrench is in the cart's bag");

            // In the cart the bag has the shape that fits the bin, whatever goes in it there.
            Mesh inBin = cart.Bag.GetComponent<MeshFilter>().sharedMesh;
            Assert.AreEqual("TrashBagInCartMesh", inBin.name);

            // With more than one thing on it, each is picked under the menu's Take. The first is the bag, its own shape again.
            List<InteractionEntry> viable = InteractionDiscovery.GetViableInteractionsFromTarget(
                Body.GetComponent<Hands>().GetActiveInteractionSource(), cart.gameObject, frame, IntentType.Help, out InteractionEvent context);
            RadialMenuNode menu = RadialMenuTreeBuilder.Build(viable.Select(entry => entry.Interaction).ToList(), context);
            RadialMenuNode take = menu.Children.Single(node => node.IsCategory && node.Label == "Take");
            CollectionAssert.AreEquivalent(cart.Slots.Where(slot => slot.Stored != null).Select(slot => slot.Stored.Name),
                take.Children.Select(node => node.Label));
            TrashBag bag = cart.Bag;
            yield return Run(cart.gameObject, frame, "PickFromCartInteraction");
            yield return WaitFor(() => Hand.ItemInHand != null && Hand.ItemInHand.gameObject == bag.gameObject, "the bag is taken from the menu");
            Assert.AreNotSame(inBin, bag.GetComponent<MeshFilter>().sharedMesh, "Off the cart the bag looks as it did");
        }

        [UnityTest]
        public IEnumerator Cart_StoodAcrossADoorway_TurnsAndFollowsThroughIt()
        {
            AirLockOpener door = Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None).Single();
            yield return WaitFor(() => door.IsPowered, "the door's APC powers it");
            Assert.IsTrue(door.ServerDebugHoldOpen(), "The door opens");
            ChangesRoom = true;
            EmptyHands(Body);

            // The door joins the main room and the side room along x; the cart is long along z.
            Vector3 doorway = door.transform.position;
            float side = Mathf.Sign(ScenarioAtmos.SideRoom.center.x - doorway.x);
            GameObject cart = Place("JanitorialCart", new Vector3(doorway.x - (side * 2f), 0f, doorway.z));
            Draggable drag = cart.GetComponent<Draggable>();
            Teleport(Body, new Vector3(doorway.x - (side * 0.9f), Body.transform.position.y, doorway.z));
            Body.transform.rotation = Quaternion.LookRotation(Vector3.left * side);
            yield return Hold(0.4f);
            Assert.IsNull(Body.GetComponent<InteractionController>().RunInteractionForTesting(cart, cart.transform.position, "DragInteraction", IntentType.Help));
            yield return WaitFor(() => drag.Dragged, "the drag starts");

            Vector3 from = Body.transform.position;
            Vector3 to = new(doorway.x + (side * 2.6f), from.y, doorway.z);
            for (float walked = 0f; walked < 1f; walked += 1.4f * Time.deltaTime / Vector3.Distance(from, to))
            {
                Teleport(Body, Vector3.Lerp(from, to, walked));
                yield return null;
            }

            yield return Hold(0.5f);
            Assert.IsTrue(drag.Dragged, $"Nothing held it back; it is {cart.transform.position.x - doorway.x} m past the door");
            Assert.Greater((cart.transform.position.x - doorway.x) * side, 0.4f, "It came through the doorway");
            Assert.Greater(Mathf.Abs(cart.transform.forward.x), 0.9f, "Lengthways");
            Body.GetComponent<HumanoidLivingController>().CmdReleaseDrag();
        }

        [UnityTest]
        public IEnumerator CartPack_StandsTheCartBesideItsCrate_OnceItIsOpened()
        {
            ChangesRoom = true;
            SupplyPack pack = Resources.FindObjectsOfTypeAll<SupplyCatalog>().SelectMany(catalog => catalog.Packs).First(found => found.Id == "supplies-janitorial-cart");
            SupplyCrate crate = Place("SupplyCrate", CartCell).GetComponent<SupplyCrate>();
            yield return Hold(0.2f);
            crate.ServerPack(pack, new CrateShipment { OrderId = 1 });
            yield return Hold(0.2f);
            Assert.IsNull(Object.FindAnyObjectByType<JanitorialCart>(), "It is packed in the crate");
            Assert.AreEqual(1, crate.Furniture.Count);

            Assert.IsTrue(crate.ServerOpen(), "The lid comes off");
            JanitorialCart cart = null;
            yield return WaitFor(() => (cart = Object.FindAnyObjectByType<JanitorialCart>()) != null, "the cart comes out of its crate");
            Assert.AreEqual(0, crate.Furniture.Count, "Nothing is left inside");
            Assert.Less(Vector3.Distance(cart.transform.position, crate.transform.position), 1.6f, "It stands beside the crate");
        }

        [UnityTest]
        public IEnumerator Foam_WashesWhoAndWhatStandsInIt()
        {
            ChangesRoom = true;
            Vector3 here = Body.transform.position;
            CharacterSoot look = Body.GetComponent<CharacterSoot>();
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            Item held = PutInHand(Items.Wrench);
            Item loose = items.SpawnItem(Items.Crowbar, here + new Vector3(0.3f, 0.1f, 0.2f), Quaternion.identity);
            ClothSoot worn = Body.GetComponent<ClothesDisplayer>().ServerShownClothes().Select(shown => shown.Item)
                .Where(item => item != null).Select(item => item.GetComponent<ClothSoot>()).First(soot => soot != null);
            yield return Hold(0.5f);

            look.AddBlood(here + new Vector3(0.6f, 1f, 0f), 1.5f);
            Bloody(held);
            Bloody(loose);
            worn.ServerPublishSoles(0x80FF0000UL);
            yield return Hold(0.3f);
            Assert.IsTrue(look.Bloodied, "The person has blood on them");

            Assert.IsTrue(CleanerFoam.ServerBurst(here, out float floor, out int mapId, out Vector2Int[] tiles, out byte[] steps, out byte[] walled), "Foam spreads");
            CleanerFoamView.Play(floor, mapId, tiles, steps, walled);
            yield return WaitFor(() => !look.Bloodied, "the foam washes the person");
            yield return WaitFor(() => !IsBloody(held), "and what they hold");
            yield return WaitFor(() => !IsBloody(loose), "and what lies in it");
            yield return WaitFor(() => worn.Soles == 0UL, "and what they wear");
        }

        [UnityTest]
        public IEnumerator CleanerGrenade_BurstsOnce_WhenItsFuseRunsOut()
        {
            ChangesRoom = true;
            Vector3 here = Body.transform.position;
            CleanerGrenade grenade = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.CleanerGrenade, here + new Vector3(0.3f, 0.1f, 0.2f), Quaternion.identity)
                .GetComponent<CleanerGrenade>();
            yield return Hold(0.3f);
            Assert.IsFalse(grenade.Primed, "It lies there unprimed");

            float fuse = grenade.FuseSeconds;
            grenade.ServerPrime(null);
            yield return Hold(fuse * 0.5f);
            Assert.IsTrue(grenade != null && grenade.Primed, "Halfway through its fuse it is still there");
            Assert.IsFalse(CleanerFoam.Covers(here), "and nothing has burst");

            // A second go at it doesn't set the fuse back.
            grenade.ServerPrime(null);
            yield return WaitFor(() => grenade == null || !grenade.IsSpawned, "it bursts and is gone", (fuse * 0.5f) + 1f);
            yield return WaitFor(() => CleanerFoam.Covers(here), "foam lies where it was", 1f);
            Assert.AreEqual(1, Object.FindObjectsByType<CleanerFoam>(FindObjectsSortMode.None).Length, "It bursts once");

            // The foam goes with the round, or it would clean and trip people in the next.
            yield return ReloadRoom();
            Assert.IsFalse(CleanerFoam.Covers(here), "No floor of the new round has foam on it");
            Assert.AreEqual(0, Object.FindObjectsByType<CleanerFoam>(FindObjectsSortMode.None).Length, "nor is any still spreading");
            Assert.AreEqual(0, Object.FindObjectsByType<CleanerFoamView>(FindObjectsSortMode.None).Length, "or drawn");
        }

        private static void Bloody(Item item)
        {
            MaterialPropertyBlock block = new();
            Renderer renderer = item.GetComponentInChildren<MeshRenderer>();
            renderer.GetPropertyBlock(block, 0);
            block.SetVector(BloodId, new Vector4(0.5f, 1f, 0f, 0f));
            renderer.SetPropertyBlock(block, 0);
        }

        private static bool IsBloody(Item item)
        {
            MaterialPropertyBlock block = new();
            item.GetComponentInChildren<MeshRenderer>().GetPropertyBlock(block, 0);
            return block.GetVector(BloodId) != Vector4.zero;
        }

        private JanitorialCart PlaceCart()
        {
            ChangesRoom = true;
            EmptyHands(Body);
            return Place("JanitorialCart", CartCell).GetComponent<JanitorialCart>();
        }

        private static GameObject Place(string tile, Vector3 position)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            PlaceResult placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset(tile), position, Direction.North, replaceExisting: false);
            Assert.IsTrue(placed.Success, $"{tile} can be placed");
            return placed.Instance;
        }

        /// <summary>Stands the body beside the cart, facing <paramref name="point"/>.</summary>
        private IEnumerator Reach(Vector3 point)
        {
            Teleport(Body, new Vector3(CartCell.x - 0.9f, Body.transform.position.y, point.z));
            Body.transform.rotation = Quaternion.LookRotation(Vector3.right);
            yield return Hold(0.4f);
        }

        private Item PutInHand(string id)
        {
            EmptyHands(Body);
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItem(id, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(Hand.Container.AddItem(item), id + " goes in the hand");
            return item;
        }

        /// <summary>A plain click on <paramref name="target"/> at <paramref name="point"/> does <paramref name="interaction"/>, and it is done.</summary>
        private IEnumerator Click(GameObject target, Vector3 point, string interaction)
        {
            string runs = null;
            string all = null;
            for (float waited = 0f; waited < 3f && runs != interaction; waited += Time.deltaTime)
            {
                List<InteractionEntry> viable = InteractionDiscovery.GetViableInteractionsFromTarget(
                    Body.GetComponent<Hands>().GetActiveInteractionSource(), target, point, IntentType.Help, out _);
                int click = InteractionPipeline.DefaultIndex(viable);
                runs = click < 0 ? null : viable[click].Interaction.GetType().Name;
                all = string.Join(", ", viable.Select(entry => entry.Interaction.GetType().Name));
                yield return null;
            }

            Assert.AreEqual(interaction, runs, "What a click does, of " + all);
            yield return Run(target, point, interaction);
        }

        private IEnumerator Run(GameObject target, Vector3 point, string interaction)
        {
            string refusal = null;
            for (float waited = 0f; waited < 3f; waited += Time.deltaTime)
            {
                refusal = Body.GetComponent<InteractionController>().RunInteractionForTesting(target, point, interaction, IntentType.Help);
                if (refusal == null)
                {
                    yield break;
                }

                yield return null;
            }

            Assert.Fail(refusal);
        }
    }
}
