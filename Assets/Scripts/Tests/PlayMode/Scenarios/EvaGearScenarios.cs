using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Abilities;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Examine;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: each kind of hit wears a worn hardsuit's seal by its own share until it punctures, the intact suit keeps body blood from showing, the torn suit still holds off most of the cold, and the holder sees it on the alert stack and on examine (armor §3, §6; ApplyArmorAbsorption, ApplyWornSeal, WoundVfx, AtmosAlertStackMapper, SealedGearItemExtension) · Not cheaper because: crosses console damage, worn containers, the item SyncVar and the health snapshot in one host
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.EvaGear)]
    public class EvaGearScenarios : ScenarioFixture
    {
        // Prefab GUIDs, the keys of the Items database.
        private const string Hardsuit = "e5e035169e67c766b8bc119007b84634";
        private const string TruckerCap = "1ef3c21a685ec2d4e9f0876719839d5f";
        private const string GasMask = "bf177f8bab26bc84b87fd9a971004418";
        private const string OxygenTank = "5479411218b869144b7d09d6db6dc58e";
        private const string EmergencyTank = "e220e4181141f914aa994d7672ed6ec5";
        private const string Magboots = "2ba59995b958400888f44509d7530731";
        private const string InsulatedGloves = "65679cf5a30d6dd458666804af7c3ca3";
        private const string JumpsuitGrey = "236b51ddc6f9aa94ca92579082370c06";
        private const string Toolbelt = "40d904629802fc942860ce878e78efef";

        [UnityTest]
        public IEnumerator HitsAboveTheThreshold_WearTheSealUntilItPunctures()
        {
            HumanHealthController health = Body.GetComponent<HumanHealthController>();
            EvaGearController gear = Body.GetComponent<EvaGearController>();
            ClearSlot(ContainerType.Head);
            Item suit = Wear(Hardsuit, ContainerType.ExoSuit);
            Assert.IsTrue(gear.ServerSetHelmet(true, playAudio: false), "The hardsuit deploys its integrated helmet");
            SealedGearItemExtension seal = suit.GetComponent<SealedGearItemExtension>();
            ArmorItemExtension armor = suit.GetComponent<ArmorItemExtension>();
            Assert.AreEqual(160f, armor.Integrity, "The suit starts at its authored integrity");
            yield return WaitFor(() => health.Snapshot.Environment.IsSealed, "the worn suit and helmet seal");
            Assert.AreEqual(ExamineSealKeys.IntactFallback, ExamineLine(seal));

            yield return Console.Expect($"hurt {ServerHelpers.LocalCkey} Chest 5 0", "Player hurt");
            yield return WaitFor(() => armor.Integrity < 160f, "the suit absorbs the hit");
            Assert.IsFalse(seal.IsBreached, "A fully absorbed hit leaves the seal alone");

            // A blunt blow and a burn each count half: 50 and 50 wear the seal by 40, just short of its strength of 42.
            float integrity = armor.Integrity;
            yield return Console.Expect($"hurt {ServerHelpers.LocalCkey} Chest 50 50", "Player hurt");
            yield return WaitFor(() => armor.Integrity < integrity, "the suit takes the heavy blow");
            Assert.IsFalse(seal.IsBreached, "A blow and a burn count only in part");

            WoundVfx wounds = Body.GetComponent<WoundVfx>();
            yield return WaitFor(() => health.Snapshot.GetZoneBleedingRate(BodyZone.Chest) > 0f, "the blow draws blood");
            Assert.IsFalse(wounds.IsDripping(BodyZone.Chest), "An intact suit keeps the blood in");
            // 40 puts 32 past the helmet, a wound that bleeds.
            yield return Console.Expect($"hurt {ServerHelpers.LocalCkey} Head 40 0 Slash", "Player hurt");
            yield return WaitFor(() => wounds.IsDripping(BodyZone.Head), "a head wound shows, helmet or not");

            // A bullet counts whole: a pistol round (15) adds 5 over the threshold of 10.
            yield return Console.Expect($"hurt {ServerHelpers.LocalCkey} Chest 15 0 Piercing", "Player hurt");
            yield return WaitFor(() => health.Snapshot.Environment.IsBreached, "the breach reaches the snapshot");
            yield return WaitFor(() => wounds.IsDripping(BodyZone.Chest), "a punctured suit lets the blood show");

            Assert.IsTrue(seal.IsBreached, "Wear adds up across hits");
            Assert.IsFalse(health.Snapshot.Environment.IsSealed, "A breach breaks the whole seal");
            Assert.AreEqual(0.75f, health.Snapshot.Environment.ColdProtection, "The torn suit still holds off most of the cold");
            Assert.AreEqual(
                AtmosAlertStackMapper.Severity.Warning,
                AtmosAlertStackMapper.Compute(health.Snapshot.Environment).SealBreach,
                "Room air makes the breach a warning");
            Assert.AreEqual(ExamineSealKeys.BreachedFallback, ExamineLine(seal));
        }

        [UnityTest]
        public IEnumerator Internals_FeedFromSuitStorageUntilTheTankLeaves()
        {
            HumanHealthController health = Body.GetComponent<HumanHealthController>();
            EvaGearController gear = Body.GetComponent<EvaGearController>();
            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            AttachedContainer storage = inventory.Containers.Single(worn => worn.ContainerType == ContainerType.SuitStorage);
            foreach (AttachedContainer pocket in inventory.Containers.Where(worn => worn.ContainerType == ContainerType.Pocket))
                pocket.Dump();
            Item tank = SubSystems.Get<ItemSubSystem>().SpawnItem(OxygenTank, Vector3.up, Quaternion.identity);
            Assert.IsFalse(storage.CanContainItem(tank), "Suit storage needs a worn suit");

            ClearSlot(ContainerType.Head);
            Item suit = Wear(Hardsuit, ContainerType.ExoSuit);
            Assert.IsTrue(gear.ServerSetHelmet(true, playAudio: false), "The hardsuit deploys its integrated helmet");
            storage.AddItem(tank);
            GasTankItemExtension supply = tank.GetComponent<GasTankItemExtension>();
            yield return WaitFor(() => gear.InternalsAvailable, "a sealed helmet and a tank offer internals");
            Assert.IsFalse(gear.InternalsOn, "Internals are a deliberate switch");

            gear.ServerSetInternals(true);
            yield return WaitFor(() => health.Snapshot.Environment.OnInternals, "the breath comes from the tank");
            yield return WaitFor(() => supply.Fill < 1f, "breathing draws on the tank");

            supply.ServerDraw(supply.Contents.TotalMoles, MatterAccount.Admin);
            yield return WaitFor(() => health.Snapshot.Environment.TankFill <= 0f, "the snapshot sees the empty tank");
            AtmosAlertStackMapper.AtmosAlertSignals alerts = AtmosAlertStackMapper.Compute(health.Snapshot.Environment);
            Assert.AreEqual(AtmosAlertStackMapper.Severity.Critical, alerts.LowOxygen, "An empty tank is not room air");
            Assert.AreEqual(AtmosAlertStackMapper.Severity.Critical, alerts.TankLow);

            ItemLifecycle.ServerReleaseInPlace(tank);
            yield return WaitFor(() => !gear.InternalsOn, "losing the tank turns internals off");
            Assert.IsFalse(gear.InternalsAvailable);
        }

        [UnityTest]
        public IEnumerator Mask_NeedsASmallTankInThePocket()
        {
            EvaGearController gear = Body.GetComponent<EvaGearController>();
            AttachedContainer pocket = Body.GetComponent<HumanInventory>().Containers.First(worn => worn.ContainerType == ContainerType.Pocket);
            pocket.Dump();
            Item full = SubSystems.Get<ItemSubSystem>().SpawnItem(OxygenTank, Vector3.up, Quaternion.identity);
            Assert.IsFalse(pocket.CanContainItem(full), "A full tank is too big for a pocket");

            Wear(GasMask, ContainerType.Mask);
            yield return null;
            Assert.IsFalse(gear.InternalsAvailable, "A mask alone connects to nothing");

            SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(EmergencyTank, pocket);
            yield return WaitFor(() => gear.InternalsAvailable, "a mask and a pocket tank offer internals");
        }

        [UnityTest]
        public IEnumerator ApplyOxygen_DrawsFromTheTankUntilItIsEmpty()
        {
            HumanHealthController health = Body.GetComponent<HumanHealthController>();
            yield return Console.Expect("spawn OxygenTank hand", "spawned in hand");
            GasTankItemExtension tank = Body.GetComponent<Hands>().SelectedHand.ItemInHand.GetComponent<GasTankItemExtension>();
            while (health.Snapshot.Pools.OxyDebt < HealthConstants.TreatmentOxyDebtThreshold)
            {
                health.TickHealth(atmosphereO2: 0f);
            }

            InteractionController interactions = Body.GetComponent<InteractionController>();
            Vector3 head = Body.GetComponentsInChildren<ZoneTargetCollider>(true)
                .First(target => target.Zone == BodyZone.Head)
                .GetComponent<Collider>().bounds.center;
            string refusal = interactions.RunInteractionForTesting(Body.gameObject, head, "Apply oxygen", IntentType.Help);
            Assert.IsNull(refusal, refusal);
            yield return WaitFor(() => tank.Fill < 1f, "the treatment draws on the tank");

            tank.ServerDraw(tank.Contents.TotalMoles, MatterAccount.Admin);
            yield return null;
            Assert.IsNotNull(
                interactions.RunInteractionForTesting(Body.gameObject, head, "Apply oxygen", IntentType.Help),
                "An empty tank treats nobody");
        }

        [UnityTest]
        public IEnumerator Magboots_NeedBothFeetAndHoldAgainstWindUntilOnTheFloor()
        {
            EvaGearController gear = Body.GetComponent<EvaGearController>();
            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            HumanoidLivingController movement = Body.GetComponent<HumanoidLivingController>();
            AttachedContainer feet = Worn(ContainerType.ShoeLeft);
            feet.Dump();

            Item boots = Wear(Magboots, ContainerType.ShoeLeft);
            yield return WaitFor(() => gear.MagbootsAvailable, "the pair offers magboots");
            Assert.IsFalse(gear.MagbootsOn, "Magboots are a deliberate switch");
            gear.ServerSetMagboots(true);
            yield return WaitFor(() => gear.MagbootsAnchored, "the boots hold");
            Assert.AreEqual(HealthConstants.MagbootSpeedFactor, movement.GearSpeedFactor, "Holding on costs speed");
            Assert.AreEqual(HealthConstants.MagbootSpeedFactor, movement.LocomotionPlaybackRate, 0.001f, "The gait slows with the body");

            Vector3 start = ragdoll.WindSamplePosition;
            ragdoll.ServerApplyWind(Vector3.right * 30f);
            yield return Hold(0.5f);
            Assert.AreEqual(BodyPresentationState.Locomotion, ragdoll.Presentation, "A violent gust cannot knock an anchored body down");
            Assert.That(Vector3.Distance(ragdoll.WindSamplePosition, start), Is.LessThan(0.01f), "Nor pull it");

            ragdoll.ServerApplyBlast(Vector3.right * 2f, knockdown: false);
            yield return Hold(0.5f);
            Assert.That(Vector3.Distance(ragdoll.WindSamplePosition, start), Is.LessThan(0.01f), "Boots hold through a distant blast");

            ragdoll.ServerKnockdown(1f);
            yield return WaitFor(() => ragdoll.IsKnockedDown, "something else floors the wearer");
            Assert.IsFalse(gear.MagbootsAnchored, "Boots on the floor hold nothing");
            Assert.AreEqual(1f, movement.GearSpeedFactor);
            start = ragdoll.WindSamplePosition;
            ragdoll.ServerApplyWind(Vector3.right * 30f);
            yield return Hold(0.5f);
            Assert.That(ragdoll.WindSamplePosition.x, Is.GreaterThan(start.x + 0.1f), "The wind takes a floored wearer");
            yield return WaitFor(() => !ragdoll.IsKnockedDown, "the wearer recovers", 10f);

            ItemLifecycle.ServerReleaseInPlace(boots);
            yield return WaitFor(() => !gear.MagbootsOn, "taking the pair off turns them off");
            Assert.IsFalse(gear.MagbootsAvailable);
        }

        [UnityTest]
        public IEnumerator WornGear_PutsItsSwitchesOnTheAbilityBar()
        {
            EvaGearController gear = Body.GetComponent<EvaGearController>();
            EvaGearAbilities switches = Body.GetComponent<EvaGearAbilities>();
            AbilitySlotModel bar = SubSystems.Get<AbilitySubSystem>().Slots;
            IAbilitySource Slot(AbilityDefinition definition) => bar.Sources.FirstOrDefault(source => source.Definition == definition);

            ClearSlot(ContainerType.Head);
            // Both pockets: a job's kit may carry a tank in either.
            foreach (AttachedContainer pocket in Body.GetComponent<HumanInventory>().Containers.Where(worn => worn.ContainerType == ContainerType.Pocket))
                pocket.Dump();
            Worn(ContainerType.ShoeLeft).Dump();

            Item boots = Wear(Magboots, ContainerType.ShoeLeft);
            yield return WaitFor(() => Slot(switches.Magboots) != null, "the pair puts Magboots on the bar");

            Wear(Hardsuit, ContainerType.ExoSuit);
            yield return WaitFor(() => Slot(switches.Helmet) != null, "the suit puts Helmet on the bar");
            Slot(switches.Helmet).Activate();
            yield return WaitFor(() => gear.HelmetOn && Slot(switches.Helmet).IsActive, "the slot deploys the helmet");

            Worn(ContainerType.SuitStorage).AddItem(SubSystems.Get<ItemSubSystem>().SpawnItem(OxygenTank, Vector3.up, Quaternion.identity));
            yield return WaitFor(() => Slot(switches.Internals) != null, "the helmet and tank put Internals on the bar");
            Slot(switches.Internals).Activate();
            yield return WaitFor(() => gear.InternalsOn && Slot(switches.Internals).IsActive, "the slot opens internals");

            Slot(switches.Magboots).Activate();
            yield return WaitFor(() => gear.MagbootsOn && Slot(switches.Magboots).IsActive, "the slot switches the boots on");

            ItemLifecycle.ServerReleaseInPlace(boots);
            yield return WaitFor(() => Slot(switches.Magboots) == null, "the slot leaves with the boots");
        }

        [UnityTest]
        public IEnumerator Magboots_DoNothingOverOpenSpace()
        {
            EvaGearController gear = Body.GetComponent<EvaGearController>();
            HumanoidBodyStateMachine bodyState = Body.GetComponent<HumanoidBodyStateMachine>();
            Worn(ContainerType.ShoeLeft).Dump();
            Wear(Magboots, ContainerType.ShoeLeft);
            yield return WaitFor(() => gear.MagbootsAvailable, "the pair offers magboots");

            gear.ServerSetMagboots(true);
            Assert.IsTrue(gear.MagbootsAnchored);
            bodyState.SetFloating(true);
            Assert.IsTrue(gear.MagbootsOn, "The switch stays where it is");
            Assert.IsFalse(gear.ServerAnchored(), "Nothing to hold on to");
            bodyState.SetFloating(false);
        }

        [UnityTest]
        public IEnumerator Boots_AreOneItemOnBothFeet()
        {
            return PairDressesBothSides(Magboots, ContainerType.ShoeLeft, ContainerType.ShoeRight, ClothType.ShoeLeft, ClothType.ShoeRight);
        }

        [UnityTest]
        public IEnumerator Gloves_AreOneItemOnBothHands()
        {
            return PairDressesBothSides(InsulatedGloves, ContainerType.GloveLeft, ContainerType.GloveRight, ClothType.GloveLeft, ClothType.GloveRight);
        }

        // A removal on a host used to take off the left shoe (ClothType 0) instead of the item that came off.
        // inventory-storage.md §3: nothing worn locks a garment on; what hangs on it falls off with it (DependentSlots).
        [UnityTest]
        public IEnumerator TakingOffTheJumpsuit_DropsTheBelt()
        {
            Item jumpsuit = Wear(JumpsuitGrey, ContainerType.Jumpsuit);
            Item belt = Wear(Toolbelt, ContainerType.Belt);
            Assert.AreEqual(Worn(ContainerType.Belt), belt.Container, "A belt goes on over a jumpsuit");
            Assert.IsTrue(jumpsuit.Container.CanRemoveItem(jumpsuit), "A worn belt doesn't lock the jumpsuit on");

            Worn(ContainerType.Jumpsuit).RemoveItem(jumpsuit);
            yield return null;
            Assert.IsNull(jumpsuit.Container, "The jumpsuit came off");
            Assert.IsNull(belt.Container, "The belt falls off with the jumpsuit");
            Assert.IsTrue(Worn(ContainerType.Belt).Empty);
        }

        [UnityTest]
        public IEnumerator TakingOffTheSuit_DropsTheTankInSuitStorage()
        {
            ClearSlot(ContainerType.Head);
            Item suit = Wear(Hardsuit, ContainerType.ExoSuit);
            Item tank = Wear(OxygenTank, ContainerType.SuitStorage);
            Assert.AreEqual(Worn(ContainerType.SuitStorage), tank.Container, "Suit storage takes a tank under a suit");
            Assert.IsTrue(suit.Container.CanRemoveItem(suit), "A stored tank doesn't lock the suit on");

            Worn(ContainerType.ExoSuit).RemoveItem(suit);
            yield return null;
            Assert.IsNull(suit.Container, "The suit came off");
            Assert.IsNull(tank.Container, "The tank falls off with the suit");
        }

        [UnityTest]
        public IEnumerator TakingOffGloves_LeavesTheBootsOn()
        {
            ClothedBodyPart[] parts = Body.GetComponentsInChildren<ClothedBodyPart>(true);
            GameObject[] boots = parts.Where(part => part.Type is ClothType.ShoeLeft or ClothType.ShoeRight).Select(part => part.gameObject).ToArray();
            GameObject[] hands = parts.Where(part => part.Type is ClothType.GloveLeft or ClothType.GloveRight).Select(part => part.gameObject).ToArray();
            Wear(Magboots, ContainerType.ShoeLeft);
            Item gloves = Wear(InsulatedGloves, ContainerType.GloveLeft);
            yield return WaitFor(() => boots.All(part => part.activeSelf) && hands.All(part => part.activeSelf), "boots and gloves show");

            ItemLifecycle.ServerReleaseInPlace(gloves);
            yield return WaitFor(() => hands.All(part => !part.activeSelf), "taking the gloves off bares both hands");
            Assert.IsTrue(boots.All(part => part.activeSelf), "The boots stay on");
        }

        private IEnumerator PairDressesBothSides(string pair, ContainerType first, ContainerType second, ClothType firstCloth, ClothType secondCloth)
        {
            ClothedBodyPart[] parts = Body.GetComponentsInChildren<ClothedBodyPart>(true);
            GameObject firstPart = parts.Single(part => part.Type == firstCloth).gameObject;
            GameObject secondPart = parts.Single(part => part.Type == secondCloth).gameObject;
            AttachedContainer worn = Worn(first);
            worn.Dump();

            Item item = Wear(pair, first);
            SS3D.Systems.Inventory.Containers.Cloth cloth = item.GetComponent<SS3D.Systems.Inventory.Containers.Cloth>();
            yield return WaitFor(
                () => firstPart.GetComponent<SkinnedMeshRenderer>().sharedMesh == cloth.GetClothMesh(firstCloth)
                    && secondPart.GetComponent<SkinnedMeshRenderer>().sharedMesh == cloth.GetClothMesh(secondCloth),
                "one item dresses both sides");
            Assert.IsFalse(Worn(second).CanContainItem(item), "The second side takes nothing while the first is on the body");

            ItemLifecycle.ServerReleaseInPlace(item);
            yield return WaitFor(() => !firstPart.activeSelf && !secondPart.activeSelf, "taking it off bares both sides");
        }

        [UnityTest]
        public IEnumerator CriticalBody_CannotWorkItsSwitches()
        {
            HumanHealthController health = Body.GetComponent<HumanHealthController>();
            EvaGearController gear = Body.GetComponent<EvaGearController>();
            Worn(ContainerType.Pocket).Dump();
            Worn(ContainerType.ShoeLeft).Dump();
            Wear(GasMask, ContainerType.Mask);
            Wear(EmergencyTank, ContainerType.Pocket);
            Wear(Magboots, ContainerType.ShoeLeft);
            yield return WaitFor(() => gear.InternalsAvailable && gear.MagbootsAvailable, "the gear offers both switches");

            gear.ClientToggleInternals();
            yield return WaitFor(() => gear.InternalsOn, "a healthy body works the switch");

            // Go well past the line: the toggles land a tick later, and a natural tick on internals pays off ~0.012 debt,
            // which would lift a body sitting right at the threshold out of Critical and give it its arms back.
            while (health.Snapshot.State != HealthState.Critical
                || health.Snapshot.Pools.OxyDebt < HealthConstants.CriticalOxyDebt + 0.1f)
            {
                health.TickHealth(atmosphereO2: 0f);
            }

            Assert.IsTrue(health.Snapshot.IsConscious, "Critical is still conscious, so consciousness cannot be the gate");
            Assert.IsFalse(gear.CanSwitch);
            gear.ClientToggleInternals();
            gear.ClientToggleMagboots();
            yield return Hold(0.5f);
            Assert.IsTrue(gear.InternalsOn, "A critical body cannot switch internals off");
            Assert.IsFalse(gear.MagbootsOn, "Nor switch magboots on");
        }

        [UnityTest]
        public IEnumerator IntegratedHelmet_TogglesLocksBlocksWithHatAndRetractsWithSuit()
        {
            EvaGearController gear = Body.GetComponent<EvaGearController>();
            AttachedContainer head = Worn(ContainerType.Head);
            ClearSlot(ContainerType.Head);

            Item suit = Wear(Hardsuit, ContainerType.ExoSuit);
            yield return WaitFor(() => gear.HelmetAvailable && !gear.HelmetOn, "wearing the hardsuit offers the helmet switch");

            // A hat on the head blocks deploying the integrated helmet until removed.
            Item cap = Wear(TruckerCap, ContainerType.Head);
            Assert.IsFalse(gear.ServerSetHelmet(true, playAudio: false), "A worn hat blocks deploying the integrated helmet");
            Assert.IsFalse(gear.HelmetOn);

            cap.Delete();
            Assert.IsTrue(gear.ServerSetHelmet(true, playAudio: false), "With the head free, the integrated helmet deploys");
            yield return WaitFor(() => gear.HelmetOn && !head.Empty, "helmet deploys into head slot");

            Item helmet = head.Items.Single();
            Assert.IsFalse(head.CanRemoveItem(helmet), "A deployed integrated helmet cannot be removed directly");
            Assert.IsFalse(ItemLifecycle.ServerReleaseInPlace(helmet), "Its container keeps a deployed integrated helmet");
            Assert.IsFalse(head.Empty, "Direct removal leaves the integrated helmet in place");

            // Damage and breach the deployed helmet, then retract and redeploy: integrity and breach must persist.
            ArmorItemExtension helmetArmor = helmet.GetComponent<ArmorItemExtension>();
            SealedGearItemExtension helmetSeal = helmet.GetComponent<SealedGearItemExtension>();
            helmetArmor.ServerAbsorb(50f, 0f);
            helmetSeal.ServerTakeHit(60f, 0f, BruteType.Piercing);
            float damagedIntegrity = helmetArmor.Integrity;
            Assert.Less(damagedIntegrity, helmetArmor.Profile.MaxIntegrity);
            Assert.IsTrue(helmetSeal.IsBreached);

            Assert.IsTrue(gear.ServerSetHelmet(false, playAudio: false), "Helmet retracts cleanly");
            yield return WaitFor(() => !gear.HelmetOn && head.Empty, "retracting frees the head slot");

            Assert.IsTrue(gear.ServerSetHelmet(true, playAudio: false), "Helmet redeploys into the free head slot");
            yield return WaitFor(() => gear.HelmetOn && !head.Empty, "helmet redeploys into head slot");

            Item redeployed = head.Items.Single();
            Assert.AreEqual(damagedIntegrity, redeployed.GetComponent<ArmorItemExtension>().Integrity, 0.001f,
                "Retracting and redeploying must not repair helmet integrity");
            Assert.IsTrue(redeployed.GetComponent<SealedGearItemExtension>().IsBreached,
                "Retracting and redeploying must not heal a helmet seal breach");

            // Taking the suit off automatically retracts its integrated helmet.
            ItemLifecycle.ServerReleaseInPlace(suit);
            yield return WaitFor(() => !gear.HelmetAvailable && !gear.HelmetOn && head.Empty, "removing the suit retracts the helmet");
        }

        private void ClearSlot(ContainerType slot)
        {
            foreach (Item worn in Worn(slot).Items.ToList())
                worn.Delete();
        }

        // The first of the type: the left of the two pockets.
        private AttachedContainer Worn(ContainerType slot) => Body.GetComponent<HumanInventory>().Containers.First(worn => worn.ContainerType == slot);

        // Clears the slot first: the body wears its job's kit, and the job follows the host's saved character (an
        // Engineer starts in a hard hat), so a full slot would silently refuse the item.
        private Item Wear(string item, ContainerType slot)
        {
            AttachedContainer container = Body.GetComponent<HumanInventory>().Containers.First(worn => worn.ContainerType == slot);
            foreach (Item worn in container.Items.ToList())
                worn.Delete();
            return SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(item, container);
        }

        private static string ExamineLine(SealedGearItemExtension seal)
        {
            List<ExamineSection> sections = new();
            seal.AppendSections(null, sections);
            return sections.Single().Text;
        }
    }
}
