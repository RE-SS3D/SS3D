using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Paper;
using SS3D.Systems.ScreenEffects;
using SS3D.Systems.Tile;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SS3D.Tests
{
    // Guards: a flashbang takes the sight and hearing of whoever is close and bare, floors them and empties their hands, while sunglasses and a security headset save the one beside them; all of it wears off by itself and leaves the picture and the ears as they were · Not cheaper because: the bang runs through the live fuse, worn containers, line of sight, the replicated snapshot, the ragdoll and the local view together
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Combat)]
    public class FlashbangScenarios : ScenarioFixture
    {
        private static readonly Vector3 Stand = new(-2f, 0f, -1f);

        [UnityTest]
        public IEnumerator Flashbang_TakesTheSenses_OfTheBareOneOnly_AndTheyComeBack()
        {
            Teleport(Body, new Vector3(Stand.x, Body.transform.position.y, Stand.z));
            EmptyHands(Body);
            Clear(Body, ContainerType.Glasses, ContainerType.Mask, ContainerType.Head, ContainerType.EarLeft, ContainerType.EarRight);
            Item held = GiveHand(Body, Items.Wrench);
            Entity guarded = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
                new Vector3(Stand.x + 4f, Body.transform.position.y, Stand.z), Quaternion.Euler(0f, 270f, 0f));
            yield return Hold(0.5f);
            Clear(guarded, ContainerType.Glasses, ContainerType.Mask, ContainerType.Head, ContainerType.EarLeft, ContainerType.EarRight);
            Wear(guarded, Items.Sunglasses, ContainerType.Glasses);
            Wear(guarded, Items.HeadsetSecurity, ContainerType.EarLeft);
            EmptyHands(guarded);
            Item guardedHeld = GiveHand(guarded, Items.Wrench);

            Flashbang flashbang = SubSystems.Get<ItemSubSystem>()
                .SpawnItem(Items.Flashbang, Stand + new Vector3(2f, 0.1f, 0f), Quaternion.identity).GetComponent<Flashbang>();
            HumanHealthController body = Body.GetComponent<HumanHealthController>();
            HumanHealthController other = guarded.GetComponent<HumanHealthController>();
            yield return Hold(0.5f);
            float brute = body.Snapshot.WorstZoneBrute;
            Assert.AreEqual(0f, Whited(), "The screen shows as it is");
            Assert.AreEqual(1f, LocalHearing.Factor, "and sounds as it does");

            flashbang.ServerPrime(null);
            yield return WaitFor(() => flashbang == null || !flashbang.IsSpawned, "it goes off and is gone", flashbang.FuseSeconds + 1f);
            Assert.Greater(Senses.FlashLevel(body.Snapshot), 0.9f, "The bare one is blinded");
            Assert.IsTrue(Senses.IsDeaf(Body.gameObject), "and deaf");
            Assert.IsTrue(body.Snapshot.IsUnsteady, "and would walk unsteadily");
            Assert.IsTrue(Body.GetComponent<Ragdoll>().IsKnockedDown, "They go down");
            Assert.IsFalse(Holds(Body, held), "and drop what they held");
            Assert.AreEqual(brute, body.Snapshot.WorstZoneBrute, "It wounds nobody");
            Assert.AreEqual(0f, Senses.FlashLevel(other.Snapshot), "Sunglasses stop the flash");
            Assert.AreEqual(0f, Senses.DeafnessLevel(other.Snapshot), "and a security headset the bang at this distance");
            Assert.IsFalse(guarded.GetComponent<Ragdoll>().IsKnockedDown, "They stay up");
            Assert.IsTrue(Holds(guarded, guardedHeld), "and keep what they hold");
            yield return WaitFor(() => Whited() > 0.9f && LocalHearing.Factor < 0.2f, "the player's screen whites out and goes quiet", 1f);
            VisualElement sheet = SubSystems.Get<UiShellSubSystem>().GetLayer(UiLayer.Diegetic).Q("screen-flash");
            Assert.IsNotNull(sheet, "It lies over the HUD's panel");
            Assert.AreEqual(PickingMode.Ignore, sheet.pickingMode, "and lets clicks through");

            yield return WaitFor(() => Senses.FlashLevel(body.Snapshot) <= 0f, "the sight comes back", 6f);
            Assert.IsTrue(Senses.IsDeaf(Body.gameObject), "before the hearing does");
            yield return Hold(0.1f);
            Assert.AreEqual(0f, Whited(), "and the screen is clear");
            Assert.AreEqual(DisplayStyle.None, sheet.resolvedStyle.display, "with nothing left over it");
            yield return WaitFor(() => Senses.DeafnessLevel(body.Snapshot) <= 0f, "the hearing comes back", 9f);
            yield return WaitFor(() => LocalHearing.Factor >= 1f, "to what it was", 1f);
            yield return WaitFor(() => !body.Snapshot.IsUnsteady, "and they walk straight", 2f);

            held.Delete();
            guardedHeld.Delete();
        }

        // Guards: someone sitting where it only staggers comes out of the seat, which is free again, and a page they had open lies under the white · Not cheaper because: the seat's own sequence, the page's server round trip and the shell's layers only run together in a live session
        [UnityTest]
        public IEnumerator Flashbang_FromFurtherOff_StaggersASitterOutOfTheirSeat_AndWhitesOutTheirPage()
        {
            float floor = Body.transform.position.y;
            Clear(Body, ContainerType.Glasses, ContainerType.Mask, ContainerType.Head, ContainerType.EarLeft, ContainerType.EarRight);
            ChangesRoom = true;
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            Assert.IsTrue(tiles.CurrentMap.PlaceTileObject((TileObjectSo)tiles.GetAsset("PlasticChair"), Stand, Direction.East, true, false, false, out GameObject chair));
            ISeat seat = chair.GetComponentInChildren<ISeat>();
            Teleport(Body, new Vector3(Stand.x, floor, Stand.z));
            yield return Hold(0.4f);
            HumanoidBodyStateMachine state = Body.GetComponent<HumanoidBodyStateMachine>();
            state.ServerTrySit(seat);
            yield return WaitFor(() => seat.Phase == SeatPhase.Seated, "they sit down");

            EmptyHands(Body);
            yield return Console.Expect("spawn Paper", "spawned");
            Hand hand = Body.GetComponent<HumanInventory>().Hands.SelectedHand;
            NetworkedCanvas page = Object.FindObjectsByType<SS3D.Systems.Paper.Paper>(FindObjectsSortMode.None)
                .OrderBy(paper => Vector3.Distance(paper.transform.position, Body.transform.position)).First().Canvas;
            yield return WaitFor(() => page.SideCount == 2, "the paper arrives", 2f);

            Flashbang flashbang = SubSystems.Get<ItemSubSystem>()
                .SpawnItem(Items.Flashbang, Stand + new Vector3(4f, 0.1f, 1.5f), Quaternion.identity).GetComponent<Flashbang>();
            flashbang.ServerPrime(null);
            yield return WaitFor(() => flashbang == null || !flashbang.IsSpawned, "it goes off", flashbang.FuseSeconds + 1f);
            Assert.IsFalse(Body.GetComponent<Ragdoll>().IsKnockedDown, "This far off they don't fall");
            Assert.IsFalse(state.Snapshot.IsSeated, "but they are out of the seat");
            Assert.IsNull(seat.Sitter, "and it is free");
            yield return WaitFor(() => Whited() > 0.1f, "their screen whites out", 1f);

            // Opened while it is white, so it goes in after the sheet.
            page.ServerOpenEditor(hand, null);
            yield return WaitFor(() => PaperEditorController.OpenCanvas == page, "the page opens", 2f);
            yield return Hold(0.1f);
            VisualElement layer = SubSystems.Get<UiShellSubSystem>().GetLayer(UiLayer.Diegetic);
            Assert.Greater(layer.childCount, 1, "The page lies in the sheet's layer");
            Assert.AreEqual("screen-flash", layer[layer.childCount - 1].name, "and under it");
            page.CloseEditor();
            yield return WaitFor(() => state.Snapshot.State == BodyState.Locomotion, "they are on their feet", 3f);
            Assert.IsNull(seat.Sitter, "and it is still free");
        }

        /// <summary>How much of the player's screen the white covers, 0 to 1.</summary>
        private static float Whited() => SubSystems.Get<ScreenEffectsSubSystem>().TryGetComponent(out SensesView view) ? view.Covered : 0f;

        private static void Clear(Entity body, params ContainerType[] slots)
        {
            foreach (AttachedContainer worn in body.GetComponent<HumanInventory>().Containers.Where(worn => slots.Contains(worn.ContainerType)))
            {
                foreach (Item item in worn.Items.ToList())
                {
                    item.Delete();
                }
            }
        }

        private static void Wear(Entity body, string item, ContainerType slot) =>
            SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(item,
                body.GetComponent<HumanInventory>().Containers.First(worn => worn.ContainerType == slot));

        private static Item GiveHand(Entity body, string asset)
        {
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItem(asset, body.transform.position, Quaternion.identity);
            Assert.IsTrue(body.GetComponent<Hands>().SelectedHand.Container.AddItem(item), "The item goes in the active hand");
            return item;
        }

        private static bool Holds(Entity body, Item item) => body.GetComponent<Hands>().PlayerHands.Any(hand => hand.ItemInHand == item);
    }
}
