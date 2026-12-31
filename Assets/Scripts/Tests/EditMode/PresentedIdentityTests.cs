using NUnit.Framework;
using SS3D.Systems.Examine;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using UnityEngine;
using Cloth = SS3D.Systems.Inventory.Containers.Cloth;

namespace EditorTests
{
    /// <summary>
    /// The presented identity (examine.md §5): a card in the ID slot, bare or in a worn PDA, or a card
    /// in a hand. Pocketed cards and held PDAs do not count.
    /// </summary>
    public class PresentedIdentityTests
    {
        private static IDCard CreateCard(string name = "Ana Ruiz")
        {
            IDCard card = new GameObject("IDCard").AddComponent<IDCard>();
            card.ServerBind(new CrewRecord
            {
                Id = new CrewRecordId(7),
                Name = name,
                JobName = "Engineer",
                Department = Department.Engineering,
            });
            return card;
        }

        [Test]
        public void BareCardInIdSlotPresents()
        {
            IDCard card = CreateCard();
            AttachedContainer idSlot = IdAccessTestFixtures.CreateContainer(ContainerType.Identification);
            idSlot.AddItem(card);
            HumanInventory inventory = IdAccessTestFixtures.CreateInventory(new[] { idSlot });
            try
            {
                Assert.IsTrue(PresentedIdentity.TryResolve(inventory, out PresentedIdentity identity));
                Assert.AreEqual("Ana Ruiz", identity.Name);
                Assert.AreEqual("Engineer", identity.Job);
                Assert.AreEqual("<k=dept:engineering>Engineer</k>", identity.TaggedJob);
                Assert.AreEqual("Ana Ruiz", PresentedIdentity.DisplayName(inventory));
            }
            finally
            {
                IdAccessTestFixtures.DestroyObjects(inventory.gameObject, idSlot.gameObject, card.gameObject);
            }
        }

        [Test]
        public void CardInsidePdaInIdSlotPresents()
        {
            IDCard card = CreateCard();
            PDA pda = IdAccessTestFixtures.CreatePdaWithInsertedCard(card);
            AttachedContainer idSlot = IdAccessTestFixtures.CreateContainer(ContainerType.Identification);
            idSlot.AddItem(pda);
            HumanInventory inventory = IdAccessTestFixtures.CreateInventory(new[] { idSlot });
            try
            {
                Assert.IsTrue(PresentedIdentity.TryResolve(inventory, out PresentedIdentity identity));
                Assert.AreEqual("Ana Ruiz", identity.Name);
            }
            finally
            {
                IdAccessTestFixtures.DestroyObjects(inventory.gameObject, idSlot.gameObject, pda.gameObject, card.gameObject);
            }
        }

        /// <summary>Clients never run the server-side insert, so the PDA must find its own container.</summary>
        [Test]
        public void PdaFindsItsCardWithoutServerInsert()
        {
            IDCard card = CreateCard();
            GameObject pdaObject = new("PDA");
            PDA pda = pdaObject.AddComponent<PDA>();
            AttachedContainer pdaContainer = pdaObject.AddComponent<AttachedContainer>();
            pdaContainer.Init(new Vector2Int(1, 1), null);
            pdaContainer.AddItem(card);
            try
            {
                Assert.AreSame(card, pda.GetInsertedIdCard());
            }
            finally
            {
                IdAccessTestFixtures.DestroyObjects(pdaObject, card.gameObject);
            }
        }

        [Test]
        public void CardInPocketDoesNotPresent()
        {
            IDCard card = CreateCard();
            AttachedContainer pocket = IdAccessTestFixtures.CreateContainer(ContainerType.Pocket);
            pocket.AddItem(card);
            HumanInventory inventory = IdAccessTestFixtures.CreateInventory(new[] { pocket });
            try
            {
                Assert.IsFalse(PresentedIdentity.TryResolve(inventory, out _));
                Assert.AreNotEqual("Ana Ruiz", PresentedIdentity.DisplayName(inventory));
            }
            finally
            {
                IdAccessTestFixtures.DestroyObjects(inventory.gameObject, pocket.gameObject, card.gameObject);
            }
        }

        [Test]
        public void CardHeldInHandPresentsButHeldPdaDoesNot()
        {
            IDCard heldCard = CreateCard("Held Card");
            IDCard pdaCard = CreateCard("Pda Card");
            PDA pda = IdAccessTestFixtures.CreatePdaWithInsertedCard(pdaCard);

            AttachedContainer leftHand = IdAccessTestFixtures.CreateContainer(ContainerType.Hand);
            AttachedContainer rightHand = IdAccessTestFixtures.CreateContainer(ContainerType.Hand);
            rightHand.AddItem(pda);
            HumanInventory inventory = IdAccessTestFixtures.CreateInventory(
                System.Array.Empty<AttachedContainer>(), new[] { leftHand, rightHand });
            try
            {
                Assert.IsFalse(PresentedIdentity.TryResolve(inventory, out _), "a held PDA does not present its card");

                leftHand.AddItem(heldCard);
                Assert.IsTrue(PresentedIdentity.TryResolve(inventory, out PresentedIdentity identity));
                Assert.AreEqual("Held Card", identity.Name);
            }
            finally
            {
                IdAccessTestFixtures.DestroyObjects(
                    inventory.gameObject, leftHand.gameObject, rightHand.gameObject,
                    pda.gameObject, pdaCard.gameObject, heldCard.gameObject);
            }
        }

        [Test]
        public void NoIdFallsBackToShortLook()
        {
            HumanInventory inventory = IdAccessTestFixtures.CreateInventory(System.Array.Empty<AttachedContainer>());
            try
            {
                Assert.IsFalse(PresentedIdentity.TryResolve(inventory, out _));
                Assert.IsFalse(string.IsNullOrWhiteSpace(PresentedIdentity.DisplayName(inventory)));
                Assert.IsFalse(PresentedIdentity.TryResolve(null, out _));
            }
            finally
            {
                IdAccessTestFixtures.DestroyObjects(inventory.gameObject);
            }
        }

        /// <summary>examine.md §5's table: the face gives the real name, the ID whatever is printed on it.</summary>
        [TestCase("Milo Finch", "Milo Finch", "Milo Finch")]
        [TestCase("Milo Finch", null, "Milo Finch")]
        [TestCase("Milo Finch", "Ana Ruiz", "Milo Finch (as Ana Ruiz)")]
        [TestCase(null, "Ana Ruiz", "Ana Ruiz")]
        [TestCase(null, null, null)]
        public void FaceAndIdMakeTheName(string face, string id, string expected)
        {
            Assert.AreEqual(expected, PresentedIdentity.NameFor(face, id));
        }

        [TestCase("_hidesFace", ContainerType.Mask, true)]
        [TestCase("_hidesFacialStyle", ContainerType.Head, true)]
        [TestCase("_showsHair", ContainerType.Head, false)]
        [TestCase("_hidesFace", ContainerType.Pocket, false)]
        public void WornFaceCoverHidesTheFace(string mark, ContainerType slot, bool isHidden)
        {
            Item cover = new GameObject("Cover").AddComponent<Item>();
            UnityEditor.SerializedObject cloth = new(cover.gameObject.AddComponent<Cloth>());
            cloth.FindProperty(mark).boolValue = true;
            cloth.ApplyModifiedPropertiesWithoutUndo();
            AttachedContainer container = IdAccessTestFixtures.CreateContainer(slot);
            container.AddItem(cover);
            HumanInventory inventory = IdAccessTestFixtures.CreateInventory(new[] { container });
            try
            {
                Assert.AreEqual(isHidden, PresentedIdentity.IsFaceHidden(inventory));
            }
            finally
            {
                IdAccessTestFixtures.DestroyObjects(inventory.gameObject, container.gameObject, cover.gameObject);
            }
        }

        /// <summary>As /tg/'s <c>HIDEFACE</c>: masks and closed headgear do, open headgear doesn't.</summary>
        [TestCase("FacewearGasMask", true)]
        [TestCase("FacewearClownMask", true)]
        [TestCase("WeldingMask", true)]
        [TestCase("EngineerHardsuitHelmet", true)]
        [TestCase("HelmetHardsuitOld", true)]
        [TestCase("RadiationHood", true)]
        [TestCase("HelmetSecurity", false)]
        [TestCase("HardHatYellow", false)]
        [TestCase("ChefHat", false)]
        [TestCase("Sunglasses", false)]
        public void HeadgearHidesTheFaceOrNot(string prefab, bool hides)
        {
            GameObject item = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Content/WorldObjects/Items/Clothing/{prefab}.prefab");
            Assert.AreEqual(hides, item.GetComponent<Cloth>().HidesFace);
        }

        [Test]
        public void SelfPresentingLineNamesWhoOthersSee()
        {
            PresentedIdentity engineer = new("Marcus Voss", "Engineer", Department.Engineering);
            Assert.AreEqual("You are presenting: Marcus Voss, Engineer.",
                ExamineKeywordFormatter.StripTags(CharacterExamineDetail.PresentingLine("Marcus Voss", engineer)));
            Assert.AreEqual("You are presenting: Milo Finch.", CharacterExamineDetail.PresentingLine("Milo Finch", default));
            Assert.AreEqual("Nobody can tell who you are.", CharacterExamineDetail.PresentingLine(null, default));
        }
    }
}
