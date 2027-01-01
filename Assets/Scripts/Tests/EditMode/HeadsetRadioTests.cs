using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems;
using SS3D.Systems.Comms;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Tests;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// Which channels a worn headset carries (comms.md §6): the headset must be on an ear and have the channel's trait.
    /// </summary>
    public class HeadsetRadioTests
    {
        private readonly List<Object> _created = new();

        private Trait _general;
        private Trait _security;
        private CommsChannel _generalChannel;
        private CommsChannel _securityChannel;

        [SetUp]
        public void SetUp()
        {
            _general = CreateTrait("General");
            _security = CreateTrait("Security");
            _generalChannel = CreateChannel(_general);
            _securityChannel = CreateChannel(_security);
        }

        [TearDown]
        public void TearDown()
        {
            IdAccessTestFixtures.DestroyObjects(_created.ToArray());
            _created.Clear();
        }

        [TestCase(ContainerType.EarLeft)]
        [TestCase(ContainerType.EarRight)]
        public void WornHeadset_CarriesOnlyItsOwnChannels(ContainerType ear)
        {
            HumanInventory inventory = InventoryWith(ear, CreateHeadset(_general));

            Assert.IsTrue(HeadsetRadio.Carries(inventory, _generalChannel));
            Assert.IsFalse(HeadsetRadio.Carries(inventory, _securityChannel));
        }

        [Test]
        public void HeadsetWithSeveralTraits_CarriesEachChannel()
        {
            HumanInventory inventory = InventoryWith(ContainerType.EarLeft, CreateHeadset(_general, _security));

            Assert.IsTrue(HeadsetRadio.Carries(inventory, _generalChannel));
            Assert.IsTrue(HeadsetRadio.Carries(inventory, _securityChannel));
        }

        [Test]
        public void HeadsetInPocket_CarriesNothing()
        {
            HumanInventory inventory = InventoryWith(ContainerType.Pocket, CreateHeadset(_general));

            Assert.IsFalse(HeadsetRadio.Carries(inventory, _generalChannel));
        }

        [Test]
        public void HeadsetInHand_CarriesNothing()
        {
            AttachedContainer hand = ContainerWith(ContainerType.Hand, CreateHeadset(_general));
            HumanInventory inventory = Track(IdAccessTestFixtures.CreateInventory(new[] { hand }, new[] { hand }));

            Assert.IsFalse(HeadsetRadio.Carries(inventory, _generalChannel));
        }

        [Test]
        public void EmptyEar_CarriesNothing()
        {
            AttachedContainer ear = ContainerWith(ContainerType.EarLeft);
            HumanInventory inventory = Track(IdAccessTestFixtures.CreateInventory(new[] { ear }));

            Assert.IsFalse(HeadsetRadio.Carries(inventory, _generalChannel));
        }

        [Test]
        public void ChannelWithNoTrait_IsCarriedByNoHeadset()
        {
            HumanInventory inventory = InventoryWith(ContainerType.EarLeft, CreateHeadset(_general, _security));

            Assert.IsFalse(HeadsetRadio.Carries(inventory, CreateChannel(null)));
        }

        [Test]
        public void MissingBodyInventoryOrChannel_CarriesNothing()
        {
            HumanInventory inventory = InventoryWith(ContainerType.EarLeft, CreateHeadset(_general));

            Assert.IsFalse(HeadsetRadio.Carries((GameObject)null, _generalChannel));
            Assert.IsFalse(HeadsetRadio.Carries((HumanInventory)null, _generalChannel));
            Assert.IsFalse(HeadsetRadio.Carries(inventory, null));
        }

        [Test]
        public void CarriedOf_KeepsOnlyTheHeadsetsChannelsInOrder()
        {
            CommsChannel[] all = { _generalChannel, _securityChannel };
            HumanInventory basic = InventoryWith(ContainerType.EarLeft, CreateHeadset(_general));
            HumanInventory security = InventoryWith(ContainerType.EarLeft, CreateHeadset(_security, _general));

            CollectionAssert.AreEqual(new[] { _generalChannel }, HeadsetRadio.CarriedOf(basic.gameObject, all));
            CollectionAssert.AreEqual(all, HeadsetRadio.CarriedOf(security.gameObject, all));
            CollectionAssert.IsEmpty(HeadsetRadio.CarriedOf(null, all), "no headset");
        }

        // Guards: a client's copy of an item's traits is made from their names (TraitSerializer), not the shared assets · Not cheaper because: already pure
        [Test]
        public void TraitCopiedByName_StillCarriesItsChannel()
        {
            HumanInventory inventory = InventoryWith(ContainerType.EarLeft, CreateHeadset(CreateTrait("General")));

            Assert.IsTrue(HeadsetRadio.Carries(inventory, _generalChannel));
            Assert.IsFalse(HeadsetRadio.Carries(inventory, _securityChannel));
        }

        [Test]
        public void Living_HearOnlyWhatTheirHeadsetCarries()
        {
            HumanInventory inventory = InventoryWith(ContainerType.EarLeft, CreateHeadset(_general));

            Assert.IsTrue(CommsAudience.Hears(false, inventory.gameObject, _generalChannel));
            Assert.IsFalse(CommsAudience.Hears(false, inventory.gameObject, _securityChannel));
        }

        [Test]
        public void Deafened_HearNoRadio_ThroughTheirHeadset()
        {
            HumanInventory inventory = InventoryWith(ContainerType.EarLeft, CreateHeadset(_general));
            HumanHealthController health = inventory.gameObject.AddComponent<HumanHealthController>();
            Assert.IsTrue(CommsAudience.Hears(false, inventory.gameObject, _generalChannel), "with ears that work");

            HealthSnapshot deaf = HealthSnapshot.Default;
            deaf.Deafness = new SenseLoss(uint.MaxValue, 1f);
            PrivateFields.Set(health, "_snapshot", deaf);

            Assert.IsFalse(CommsAudience.Hears(false, inventory.gameObject, _generalChannel), "deafened");
        }

        // Guards: who hears no speech hears no radio either, and keeps none of it to read later (comms.md §3, §6, §9) · Not cheaper because: already pure
        [TestCase(HealthState.Critical, true, false, true, TestName = "Radio_InCriticalButAwake_IsHeard")]
        [TestCase(HealthState.Healthy, false, false, false, TestName = "Radio_PassedOut_IsNotHeard")]
        [TestCase(HealthState.Critical, true, true, false, TestName = "Radio_InCardiacArrest_IsNotHeard")]
        [TestCase(HealthState.Dead, true, false, false, TestName = "Radio_Dead_IsNotHeard")]
        public void Radio_NeedsAListenerWhoHears(HealthState state, bool conscious, bool arrest, bool hears)
        {
            HumanInventory inventory = InventoryWith(ContainerType.EarLeft, CreateHeadset(_general));
            HealthSnapshot snapshot = HealthSnapshot.Default;
            snapshot.State = state;
            snapshot.IsConscious = conscious;
            snapshot.IsCardiacArrest = arrest;
            PrivateFields.Set(inventory.gameObject.AddComponent<HumanHealthController>(), "_snapshot", snapshot);

            Assert.AreEqual(hears, CommsAudience.Hears(false, inventory.gameObject, _generalChannel));
            Assert.IsTrue(CommsAudience.Hears(true, inventory.gameObject, _generalChannel), "its ghost hears everything");
        }

        [Test]
        public void NoBody_HearsRadioOnlyAsAGhost()
        {
            Assert.IsFalse(CommsAudience.Hears(false, null, _generalChannel), "a player in the lobby");
            Assert.IsTrue(CommsAudience.Hears(true, null, _generalChannel), "a ghost");
            Assert.IsTrue(CommsAudience.Hears(true, null, _securityChannel), "a ghost, on a department channel");
        }

        [Test]
        public void RefusalNotice_NamesTheChannelInFull()
        {
            _generalChannel.name = "Public";
            _generalChannel.DisplayTitle = "General";
            StringAssert.Contains("headset with the General channel", HeadsetRadio.RefusalNotice(_generalChannel));

            CommsChannel builtInOnly = CreateChannel(null);
            builtInOnly.name = "Binary";
            StringAssert.Contains("Only robots and the AI can use the Binary channel", HeadsetRadio.RefusalNotice(builtInOnly));
        }

        private HumanInventory InventoryWith(ContainerType slot, Item item) =>
            Track(IdAccessTestFixtures.CreateInventory(new[] { ContainerWith(slot, item) }));

        private AttachedContainer ContainerWith(ContainerType slot, Item item = null)
        {
            AttachedContainer container = Track(IdAccessTestFixtures.CreateContainer(slot));
            if (item != null)
            {
                container.AddItem(item);
                CollectionAssert.Contains(container.Items, item, "the headset went in");
            }

            return container;
        }

        private Item CreateHeadset(params Trait[] traits)
        {
            Item item = Track(new GameObject("Headset").AddComponent<Item>());
            item.Init("Headset", 0.2f, new List<Trait>(traits));
            return item;
        }

        private Trait CreateTrait(string traitName)
        {
            Trait trait = ScriptableObject.CreateInstance<Trait>();
            trait.Name = traitName;
            _created.Add(trait);
            return trait;
        }

        private CommsChannel CreateChannel(Trait required)
        {
            CommsChannel channel = ScriptableObject.CreateInstance<CommsChannel>();
            channel.RequiredTraitInHeadset = required;
            _created.Add(channel);
            return channel;
        }

        /// <summary>Destroys the component's whole object after the test.</summary>
        private T Track<T>(T component) where T : Component
        {
            _created.Add(component.gameObject);
            return component;
        }
    }
}