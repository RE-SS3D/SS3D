using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Comms;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Stamina;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a stun baton hit floors a combat dummy and drains stamina (combat.md §5), an intact hardsuit that stops the taser does not stop the baton, and a live baton makes its target stutter · Not cheaper because: the knockdown lives on a spawned body's Ragdoll and its server-side physics authority
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Combat)]
    public class StunBatonScenarios : ScenarioFixture
    {
        [UnityTest]
        public IEnumerator BatonHit_KnocksDownThroughAHardsuit_AndDrainsStamina()
        {
            var spawn = new Vector3(0f, Body.transform.position.y, ScenarioAtmos.MainRoom.yMin + 1f);
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(spawn, Quaternion.identity);
            AttachedContainer suitSlot = dummy.GetComponent<HumanInventory>().Containers.Single(c => c.ContainerType == ContainerType.ExoSuit);
            SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.SyndicateHardsuit, suitSlot);
            yield return Hold(0.5f);
            StaminaController stamina = dummy.GetComponent<StaminaController>();
            float before = stamina.CurrentStamina;

            MeleeWeaponProfile baton = MeleeWeaponProfile.StunBaton;
            MeleeHitInteraction.ServerApplyLivingHit(baton, dummy.GetComponentInChildren<HumanHealthController>(), BodyZone.Chest);
            yield return Hold(0.2f);

            Assert.IsTrue(dummy.GetComponent<Ragdoll>().IsKnockedDown, "A contact stun ignores the hardsuit that stops taser prongs");
            // CurrentStamina is a 0..1 share of the bar; the drain is in absolute points of StaminaFactory.DefaultMax.
            Assert.That(before - stamina.CurrentStamina, Is.EqualTo(baton.StaminaDamage / StaminaFactory.DefaultMax).Within(0.05f),
                "The full stamina drain lands");
        }

        [UnityTest]
        public IEnumerator LiveBatonHit_MakesItsTargetStutter()
        {
            var spawn = new Vector3(0f, Body.transform.position.y, ScenarioAtmos.MainRoom.yMin + 1f);
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(spawn, Quaternion.identity);
            StunBaton baton = SubSystems.Get<ItemSubSystem>()
                .SpawnItem(Items.StunBaton, Body.transform.position, Quaternion.identity).GetComponent<StunBaton>();
            yield return Hold(0.5f);
            LocalSpeechEmitter speech = dummy.GetComponent<LocalSpeechEmitter>();

            baton.ServerOnLivingConnect(MeleeWeaponProfile.StunBaton, Body.gameObject, dummy.gameObject);
            Assert.IsFalse(speech.IsStuttering, "Switched off, it is only a club");

            baton.Toggle();
            baton.ServerOnLivingConnect(MeleeWeaponProfile.StunBaton, Body.gameObject, dummy.gameObject);
            Assert.IsTrue(dummy.GetComponent<Ragdoll>().IsKnockedDown, "The current floors the dummy");
            Assert.IsTrue(speech.IsStuttering, "And makes it stutter");
            baton.Item.Delete();
        }

        [UnityTest]
        public IEnumerator TelescopicBaton_KnocksDownOnlyExtended_AndOnceEveryFourSeconds()
        {
            var spawn = new Vector3(0f, Body.transform.position.y, ScenarioAtmos.MainRoom.yMin + 1f);
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(spawn, Quaternion.identity);
            TelescopicBaton baton = SubSystems.Get<ItemSubSystem>()
                .SpawnItem(Items.TelescopicBatonBronze, Body.transform.position, Quaternion.identity).GetComponent<TelescopicBaton>();
            yield return Hold(0.5f);

            Assert.AreEqual(0f, baton.ServerStun(baton.StunProfile, Body.gameObject, dummy.gameObject).KnockdownSeconds, "Collapsed");
            baton.Toggle();
            yield return Hold(0.2f);
            Assert.AreEqual(SizeClass.Normal, baton.Item.SizeClass, "Extended, it no longer fits a pocket");
            Assert.AreEqual(1.5f, baton.ServerStun(baton.StunProfile, Body.gameObject, dummy.gameObject).KnockdownSeconds);
            Assert.IsTrue(baton.IsRecharging);
            Assert.AreEqual(0f, baton.ServerStun(baton.StunProfile, Body.gameObject, dummy.gameObject).KnockdownSeconds, "Too soon");
            baton.Item.Delete();
        }
    }
}
