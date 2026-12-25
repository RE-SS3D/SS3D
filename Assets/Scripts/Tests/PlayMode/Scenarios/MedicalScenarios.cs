using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Hallucinations;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.ScreenEffects;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a bleeding wound can be bandaged by the wounded player (health §treatment, BandageInteraction), a brute patch
    // heals brute and is used up (DressingInteraction), and a drunk toxin raises the toxin pool until an injected antitoxin
    // brings it down (2026-12_matter-model.md phase 3, BodyReagents); LSD reaches the view (chemistry.md §8b) · Not cheaper because: crosses console spawn, inventory,
    // the interaction RPC, the Human prefab's components and the health tick in one host
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Medical)]
    public class MedicalScenarios : ScenarioFixture
    {
        [UnityTest]
        public IEnumerator BandageOnSelf_StopsBleeding([Values(BodyZone.Chest, BodyZone.LeftLeg)] BodyZone zone)
        {
            HumanHealthController health = Body.GetComponent<HumanHealthController>();
            // The Bartender's and Security's armor vest would keep a chest blow from bleeding.
            if (Body.GetComponent<HumanInventory>().TryGetTypeContainer(ContainerType.ExoSuit, 0, out AttachedContainer suit))
            {
                foreach (Item worn in suit.Items.ToList())
                {
                    worn.Delete();
                }
            }

            yield return Console.Expect("spawn MedicalPatch hand", "spawned in hand");
            yield return Console.Expect($"hurt {ServerHelpers.LocalCkey} {zone} 30 0", "Player hurt");
            yield return WaitFor(() => health.Snapshot.IsZoneBleeding(zone), $"the {zone} wound bleeds");

            InteractionController interactions = Body.GetComponent<InteractionController>();
            string refusal = interactions.RunInteractionForTesting(Body.gameObject, ZoneCentre(zone), "BandageInteraction", IntentType.Help);
            Assert.IsNull(refusal, refusal);

            yield return WaitFor(() => !health.Snapshot.IsZoneBleeding(zone), $"the bandage stops the {zone} bleeding");
        }

        [UnityTest]
        public IEnumerator BrutePatch_HealsTheZone_AndIsUsedUp()
        {
            const BodyZone zone = BodyZone.LeftArm;
            HumanHealthController health = Body.GetComponent<HumanHealthController>();
            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            InteractionController interactions = Body.GetComponent<InteractionController>();
            yield return Console.Expect("spawn BrutePatch hand", "spawned in hand");
            Assert.IsNotNull(inventory.Hands.SelectedHand.ItemInHand, "The patch is in hand");

            Assert.IsNotNull(interactions.RunInteractionForTesting(Body.gameObject, ZoneCentre(zone), "Apply brute patch", IntentType.Help),
                "An unhurt body has nothing for it to heal, so it isn't offered");

            yield return Console.Expect($"hurt {ServerHelpers.LocalCkey} {zone} 30 0", "Player hurt");
            yield return WaitFor(() => health.DebugDetail.GetZone(zone).Brute > 0f, $"the {zone} takes brute");
            float hurt = health.DebugDetail.GetZone(zone).Brute;
            // The blow throws the body about 30 cm for most of a second; a click on the arm then would land on the chest.
            yield return Hold(1.2f);

            Assert.IsNotNull(interactions.RunInteractionForTesting(Body.gameObject, ZoneCentre(zone), "SplintInteraction", IntentType.Help),
                "An arm that isn't broken has nothing to splint, so a click can't spend the patch on it");
            string refusal = interactions.RunInteractionForTesting(Body.gameObject, ZoneCentre(zone), "Apply brute patch", IntentType.Help);
            Assert.IsNull(refusal, refusal);

            float healed = Mathf.Max(0f, hurt - HealthConstants.BrutePatchHealAmount);
            yield return WaitFor(() => health.DebugDetail.GetZone(zone).Brute <= healed + 0.5f,
                $"the patch takes {HealthConstants.BrutePatchHealAmount} brute off the {zone}");
            yield return WaitFor(() => inventory.Hands.SelectedHand.ItemInHand == null, "the patch is used up");
        }

        [UnityTest]
        public IEnumerator DrunkToxin_RaisesToxin_AndAnInjectedAntitoxin_BringsItDown()
        {
            HumanHealthController health = Body.GetComponent<HumanHealthController>();
            Assert.IsTrue(Body.TryGetComponent(out BodyReagents _), "Human.prefab carries a stomach and blood");

            yield return Console.Expect($"dose {ServerHelpers.LocalCkey} toxin 10 drink", "drank 10 mL of toxin");
            // 10 mL drunk passes 0.1 toxin about 10 s in, still rising to about 0.5 at 30 s.
            yield return WaitFor(() => health.Snapshot.Pools.ToxinConcentration > 0.1f, "the drunk toxin raises the toxin pool", 20f);

            yield return Console.Expect($"dose {ServerHelpers.LocalCkey} antitoxin 20 inject", "was injected with 20 mL of antitoxin");
            yield return WaitFor(() => health.Snapshot.Pools.ToxinConcentration < 0.02f, "the antitoxin brings it back down", 45f);
        }

        [UnityTest]
        public IEnumerator InjectedLsd_TurnsTheViewsColours_AndHurtsNobody()
        {
            HumanHealthController health = Body.GetComponent<HumanHealthController>();
            ScreenEffectsSubSystem effects = SubSystems.Get<ScreenEffectsSubSystem>();
            Assert.That(effects.GetEffectIntensity(ScreenEffectType.Trip), Is.Zero);

            yield return Console.Expect($"dose {ServerHelpers.LocalCkey} lsd 10 inject", "was injected with 10 mL of lsd");
            yield return WaitFor(() => HallucinationRules.Hallucinates(health.Snapshot), "the trip comes on", 20f);
            yield return WaitFor(() => effects.GetEffectIntensity(ScreenEffectType.Trip) > 0.2f, "the view follows it");
            Assert.That(health.Snapshot.Pools.ToxinConcentration, Is.Zero);

            // What isn't there comes 10 to 80 s apart, too long to wait for here: play one of each.
            AudioSource sound = HallucinationSubSystem.PlaySound(HallucinationRules.Sounds[0], Body.transform.position);
            Assert.IsTrue(sound != null && sound.isPlaying, "The false sound plays");
            var read = new List<string>();
            void Read(ActionLine line) => read.Add(line.Text);
            ActionMessageSubSystem messages = SubSystems.Get<ActionMessageSubSystem>();
            messages.ClientLineReceived += Read;
            messages.ShowFeeling(HallucinationRules.Lines[0], health.NetworkObject);
            messages.ClientLineReceived -= Read;
            Assert.That(read, Is.EqualTo(new[] { "You feel a tiny prick!" }));
        }

        private Vector3 ZoneCentre(BodyZone zone)
        {
            ZoneTargetCollider target = Body.GetComponentsInChildren<ZoneTargetCollider>(true).FirstOrDefault(c => c.Zone == zone);
            Assert.IsNotNull(target, $"The body has a {zone} zone collider");
            return target.GetComponent<Collider>().bounds.center;
        }
    }
}
