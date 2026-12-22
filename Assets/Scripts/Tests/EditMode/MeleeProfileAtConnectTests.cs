using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// systems/combat.md, "Profile that follows item state": a swing with a lit welder burns only if the welder is still lit
    /// and still in the hand when it lands.
    /// </summary>
    public sealed class MeleeProfileAtConnectTests
    {
        private readonly List<GameObject> _objects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _objects)
            {
                Object.DestroyImmediate(go);
            }

            _objects.Clear();
        }

        [Test]
        public void ASwing_BurnsOnlyWhileTheItemStillDoes_AndIsStillHeld()
        {
            MeleeWeaponProfile clicked = MeleeWeaponProfile.LitWelder;
            Item item = NewItem("ProfileTestWelder");
            FlameStub flame = item.gameObject.AddComponent<FlameStub>();
            flame.Lit = true;
            Hand hand = NewHand();
            Assert.IsTrue(hand.Container.AddItem(item));

            Assert.AreEqual(clicked.BurnDamage, MeleeHitInteraction.ProfileAtConnect(clicked, hand, item).BurnDamage, "lit and held");

            flame.Lit = false;
            MeleeWeaponProfile putOut = MeleeHitInteraction.ProfileAtConnect(clicked, hand, item);
            Assert.AreEqual(0f, putOut.BurnDamage, "put out during the windup");
            Assert.AreEqual(0f, putOut.FlameKelvin, "it takes no flame along either");
            Assert.AreEqual(MeleeWeaponProfile.Improvised.BruteDamage, putOut.BruteDamage, "but still clubs");

            flame.Lit = true;
            Assert.AreEqual(0f, MeleeHitInteraction.ProfileAtConnect(clicked, NewHand(), item).BurnDamage, "let go of during the windup");
        }

        [Test]
        public void ASwing_WithAnythingElse_KeepsTheProfileFromTheClick()
        {
            MeleeWeaponProfile clicked = MeleeWeaponProfile.Crowbar;

            Assert.AreEqual(clicked, MeleeHitInteraction.ProfileAtConnect(clicked, NewHand(), NewItem("ProfileTestCrowbar")));
            Assert.AreEqual(clicked, MeleeHitInteraction.ProfileAtConnect(clicked, NewHand(), null));
        }

        private Item NewItem(string name)
        {
            GameObject go = new(name);
            _objects.Add(go);
            Item item = go.AddComponent<Item>();
            item.Init(name, 1f, new List<Trait>());
            return item;
        }

        private Hand NewHand()
        {
            GameObject go = new("ProfileTestHand");
            _objects.Add(go);
            AttachedContainer container = go.AddComponent<AttachedContainer>();
            container.Init(new Vector2Int(1, 1), null);
            PrivateFields.Set(container, "_type", ContainerType.Hand);
            Hand hand = go.AddComponent<Hand>();
            hand.Container = container;
            return hand;
        }

        private sealed class FlameStub : MonoBehaviour, IMeleeProfileSource
        {
            public bool Lit { get; set; }

            public bool TryGetMeleeProfile(out MeleeWeaponProfile profile)
            {
                profile = MeleeWeaponProfile.LitWelder;
                return Lit;
            }

            public void ServerHitLanded()
            {
            }
        }
    }
}
