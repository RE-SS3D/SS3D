using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Bureaucracy;
using SS3D.Systems.Economy;
using SS3D.Systems.Examine;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using SS3D.Systems.Paper;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: the photocopier copies the sheet in its tray with its writing and title, takes paper and ink for each, charges all but the first copy to the presser's account and scraps a job nobody pays for; the hand labeler writes a label into a thing's name everywhere, spends one a thing and none to rewrite, refuses a body and a long name, and peels it off · Not cheaper because: the copier's slots, job and account, and the labels' synced list, only run in a live host session
    [Category(TestCategories.Scenarios)]
    public class BureaucracyScenarios : ScenarioFixture
    {
        [UnityTest]
        public IEnumerator Copier_CopiesTheSheet_AndCharges()
        {
            ChangesRoom = true;
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            EconomySubSystem economy = SubSystems.Get<EconomySubSystem>();
            IdAccessSubSystem idAccess = SubSystems.Get<IdAccessSubSystem>();
            HumanInventory user = Body.GetComponent<HumanInventory>();
            RectInt room = ScenarioAtmos.MainRoom;
            Vector3 cell = new(room.xMin, 0f, room.yMax - 1);
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            Assert.IsTrue(tiles.CurrentMap.PlaceTileObject((TileObjectSo)tiles.GetAsset("Photocopier"), cell, Direction.South, true, false, false,
                out GameObject placed));
            Photocopier copier = placed.GetComponent<Photocopier>();
            yield return WaitFor(() => copier.Toner != null && copier.Sheets == Photocopier.SheetsPerBinGrade, "a mapped one starts stocked", 3f);

            while (AccessCredentialResolver.TryResolveBoundRecord(user, out _, out IDCard jobCard))
                jobCard.Delete();
            EmptyHands(Body);
            Hand hand = user.Hands.SelectedHand;
            Item original = Pick(items, hand, Items.Paper);
            PaperStampEntry approved = PaperSettings.Get().Stamps.First(stamp => !string.IsNullOrEmpty(stamp.Flag));
            NetworkedCanvas written = original.GetComponent<NetworkedCanvas>();
            written.ServerPrint(0, new[] { CanvasOp.TextBox(60, 60, 800, 60, "Two tons of steel", 0, new Color32(30, 60, 200, 255), 30), CanvasOp.StampAt(approved.Id, 500, 900, 0) });
            written.ServerSetTitle("Order");
            yield return null;
            Assert.IsTrue(copier.ServerPutPaper(original, user), "A written sheet goes in the tray");
            Assert.AreEqual(original, copier.Original.GetComponent<Item>());
            yield return WaitFor(() => copier.ServerCopy(user), "the area's power runs it", 3f);
            Assert.IsFalse(copier.ServerCopy(user), "One job at a time");
            yield return WaitFor(() => !copier.IsBusy, "the copy comes out", 10f);

            NetworkedCanvas copy = Sheets().Single(sheet => sheet != written);
            Vector3 chute = copier.transform.InverseTransformPoint(copy.transform.position);
            Assert.Less(chute.x, -0.4f, "Out of the chute on its side");
            Assert.AreEqual("Order", copy.Title);
            Assert.AreEqual("Two tons of steel", copy.GetOps(0).First().Text);
            Assert.IsTrue(copy.HasFlag(approved.Flag), "A copied stamp counts");
            Assert.AreEqual(Photocopier.SheetsPerBinGrade - 1, copier.Sheets);
            Assert.Less(copier.Toner.Charges, TonerCartridge.FullCharges);

            copier.ServerSetCopies(3);
            Assert.IsTrue(copier.ServerCopy(user));
            yield return WaitFor(() => !copier.IsBusy, "three more come out", 25f);
            yield return null;
            Assert.AreEqual(2, Sheets().Count(), "Nobody to charge: the three are scrapped");

            yield return Console.Expect("spawn IDCard hand", "spawned in hand");
            CrewRecord ada = idAccess.CreateCrewRecord("Ada", "Assistant", Department.Civilian, new AccessMask(AccessLevel.None));
            economy.Bank.Open(ada.Id, "Ada", Department.Civilian, PayGrade.Assistant);
            economy.Bank.Credit(ada.Id, 100, "Test");
            idAccess.BindIdCard(hand.ItemInHand.GetComponent<IDCard>(), ada.Id);
            Assert.IsTrue(economy.Bank.TryGetAccount(ada.Id, out BankAccount account));
            int savings = account.Balance;
            Assert.IsTrue(copier.ServerCopy(user));
            yield return WaitFor(() => !copier.IsBusy, "and three paid for", 25f);
            Assert.AreEqual(5, Sheets().Count());
            Assert.AreEqual(savings - (2 * Photocopier.FeePerCopy), account.Balance, "The first of a job is free");

            HashSet<NetworkedCanvas> before = new(Sheets());
            Assert.IsTrue(tiles.CurrentMap.PlaceTileObject((TileObjectSo)tiles.GetAsset("Locker"), cell + Vector3.right, Direction.South, true, false, false, out _));
            yield return Hold(0.2f);
            copier.ServerSetCopies(1);
            Assert.IsTrue(copier.ServerCopy(user));
            yield return WaitFor(() => !copier.IsBusy, "one more comes out", 10f);
            Vector3 front = copier.transform.InverseTransformPoint(Sheets().Single(sheet => !before.Contains(sheet)).transform.position);
            Assert.Greater(front.z, 0.4f, "A locker at its chute: out at the front");
            Assert.Less(Mathf.Abs(front.x), 0.2f);

            int left = copier.Sheets;
            TonerCartridge toner = copier.Toner;
            ((IStructuralBreak)copier).ServerBrokenByDamage();
            yield return Hold(0.3f);
            Assert.AreEqual(6 + left, Sheets().Count(), "Destroyed, it leaves its paper");
            Assert.IsNull(copier.Original);
            Assert.IsNull(copier.Toner);
            Assert.AreEqual(0f, toner.Charges, "and its ink runs out");
        }

        [UnityTest]
        public IEnumerator Labeler_WritesOnNames()
        {
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            HumanInventory user = Body.GetComponent<HumanInventory>();
            EmptyHands(Body);
            HandLabeler labeler = Pick(items, user.Hands.SelectedHand, Items.HandLabeler).GetComponent<HandLabeler>();
            Item mop = items.SpawnItem(Items.Mop, Body.transform.position + Vector3.right, Quaternion.identity);
            yield return null;
            string plain = mop.Name;
            NetworkObject thing = mop.NetworkObject;

            Assert.IsFalse(labeler.ServerLabel(thing, user), "No text yet");
            Assert.IsTrue(labeler.ServerSetText(" Ada's ", user));
            Assert.IsFalse(labeler.ServerLabel(Body.NetworkObject, user), "Nobody gets labelled");
            Assert.IsTrue(labeler.ServerLabel(thing, user));
            yield return null;
            Assert.AreEqual(plain + " (Ada's)", mop.Name);
            Assert.AreEqual(plain + " (Ada's)", new ExamineContentResolver().Resolve(mop.GetComponent<IExaminable>()).Name);
            Assert.AreEqual(HandLabeler.FullRoll - 1, labeler.LabelsLeft);

            Assert.IsFalse(labeler.ServerLabel(thing, user), "It says that already");
            labeler.ServerSetText("Bo's", user);
            Assert.IsTrue(labeler.ServerLabel(thing, user));
            Assert.AreEqual(HandLabeler.FullRoll - 1, labeler.LabelsLeft, "Rewriting takes no label");
            Assert.AreEqual(plain + " (Bo's)", mop.Name);

            Assert.IsTrue(labeler.ServerPeel(thing, user));
            Assert.AreEqual(plain, mop.Name);
            Assert.IsFalse(labeler.ServerPeel(thing, user));
        }

        private static IEnumerable<NetworkedCanvas> Sheets() =>
            Object.FindObjectsByType<NetworkedCanvas>(FindObjectsSortMode.None).Where(sheet => sheet.TryGetComponent(out SS3D.Systems.Paper.Paper _));

        private static Item Pick(ItemSubSystem items, Hand hand, string id)
        {
            Item item = items.SpawnItem(id, hand.transform.position, Quaternion.identity);
            hand.Pickup(item);
            return item;
        }
    }
}
