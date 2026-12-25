using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Coimbra;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Abilities;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Examine;
using SS3D.Systems.Gravity;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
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
        private const string Sunglasses = "9b9f6bd470226a74b903e74dbe9e423a";
        private const string Headset = "db15899bc1eb2794fb2b24129852a209";
        private const string EngineerHardsuit = "fa4ddcd8f33006e4fbda5d3d7ee4436d";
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
            Assert.IsTrue(gear.ServerSetHelmet(true), "The hardsuit deploys its integrated helmet");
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
            ClearSlot(ContainerType.ExoSuit); // Some jobs start in armor.
            Assert.IsFalse(storage.CanContainItem(tank), "Suit storage needs a worn suit");

            ClearSlot(ContainerType.Head);
            Item suit = Wear(Hardsuit, ContainerType.ExoSuit);
            Assert.IsTrue(gear.ServerSetHelmet(true), "The hardsuit deploys its integrated helmet");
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
            // Enough for two treatments: a breath of the room's air may come before a click reaches the server.
            while (health.Snapshot.Pools.OxyDebt < HealthConstants.OxygenTankOxyRelief + (3f * HealthConstants.TreatmentOxyDebtThreshold))
            {
                health.TickHealth(atmosphereO2: 0f);
            }

            InteractionController interactions = Body.GetComponent<InteractionController>();
            Vector3 head = Body.GetComponentsInChildren<ZoneTargetCollider>(true)
                .First(target => target.Zone == BodyZone.Head)
                .GetComponent<Collider>().bounds.center;
            string refusal = interactions.RunInteractionForTesting(Body.gameObject, head, "OxygenTreatmentInteraction", IntentType.Help);
            Assert.IsNull(refusal, refusal);
            yield return WaitFor(() => tank.Fill < 1f, "the treatment draws on the tank");

            tank.ServerDraw(tank.Contents.TotalMoles, MatterAccount.Admin);
            yield return null;
            Assert.IsNotNull(
                interactions.RunInteractionForTesting(Body.gameObject, head, "OxygenTreatmentInteraction", IntentType.Help),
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

        // Guards: with the station's gravity off, magboots switched on by a body already floating over the deck put it back on its feet, and switched off let it float again (gravity.md §2; EvaGearController.MagbootsGrip into HumanoidSpaceSupport.GetSupportFor) · Not cheaper because: the rule passes in EditMode either way; which boots state the server's movement step hands it shows only on a live floating body
        [UnityTest]
        public IEnumerator Magboots_SwitchedOnWhileFloating_PutTheBodyBackOnTheDeck()
        {
            EvaGearController gear = Body.GetComponent<EvaGearController>();
            HumanoidBodyStateMachine state = Body.GetComponent<HumanoidBodyStateMachine>();
            GravitySubSystem gravity = SubSystems.Get<GravitySubSystem>();
            Worn(ContainerType.ShoeLeft).Dump();
            Item boots = Wear(Magboots, ContainerType.ShoeLeft);
            yield return WaitFor(() => gear.MagbootsAvailable, "the pair offers magboots");
            try
            {
                gravity.ServerSetGravity(false);
                yield return WaitFor(() => state.Snapshot.IsFloating, "the body floats off the deck");

                gear.ServerSetMagboots(true);
                yield return WaitFor(() => !state.Snapshot.IsFloating && gear.MagbootsAnchored, "the boots catch the deck");

                gear.ServerSetMagboots(false);
                yield return WaitFor(() => state.Snapshot.IsFloating, "switched off, it floats again");
            }
            finally
            {
                gravity.ServerSetGravity(true);
            }

            yield return WaitFor(() => !state.Snapshot.IsFloating, "gravity puts it down");
            ItemLifecycle.ServerReleaseInPlace(boots);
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

        // Guards: the Syndicate suit's jetpack and the helmet's lamp are ability-bar switches that exist only while their gear is worn, work through the server, switch off when the gear goes, and the lamp shines from the head only while on; the jetpack burns the suit storage tank's gas as /tg/'s does: it refuses without a tank, burns 0.01 mol switching on and per tile flown, and goes off when the tank leaves or runs dry (armor §3, §6; EvaGearController.ServerSetJetpack, ServerJetpackFlew and ServerSetHelmetLight, GasTankItemExtension.ServerVent, EvaGearAbilities, HelmetLightVisuals) · Not cheaper because: crosses the worn containers, the synced switches, the client bar and the head-bone lamp on one live body
        [UnityTest]
        public IEnumerator JetpackAndHelmetLight_AreSwitchesOfTheSuitAndTheHelmet()
        {
            EvaGearController gear = Body.GetComponent<EvaGearController>();
            EvaGearAbilities switches = Body.GetComponent<EvaGearAbilities>();
            HelmetLightVisuals lamp = Body.GetComponent<HelmetLightVisuals>();
            AbilitySlotModel bar = SubSystems.Get<AbilitySubSystem>().Slots;
            IAbilitySource Slot(AbilityDefinition definition) => bar.Sources.FirstOrDefault(source => source.Definition == definition);
            Assert.IsNotNull(switches.Jetpack, "The recipe gives the jetpack a slot look");
            Assert.IsNotNull(switches.HelmetLight, "And the lamp one");
            Assert.IsNotNull(lamp, "The recipe puts the lamp's visuals on the body");

            ClearSlot(ContainerType.Head);
            Assert.IsFalse(gear.JetpackAvailable, "No suit, no jetpack");
            gear.ServerSetJetpack(true);
            gear.ServerSetHelmetLight(true);
            Assert.IsFalse(gear.JetpackOn, "It cannot be switched on without its suit");
            Assert.IsFalse(gear.HelmetLightOn, "Nor the lamp without its helmet");

            Item suit = Wear(Hardsuit, ContainerType.ExoSuit);
            yield return WaitFor(() => Slot(switches.Jetpack) != null, "the suit puts Jetpack on the bar");
            Assert.IsNull(Slot(switches.HelmetLight), "A retracted helmet has no lamp to switch");
            Assert.IsFalse(gear.JetpackOn, "The jetpack starts off");

            string notice = null;
            void Noticed(string message) => notice = message;
            gear.OwnerNotice += Noticed;
            try
            {
                Slot(switches.Jetpack).Activate();
                yield return WaitFor(() => notice != null, "the switch answers");
            }
            finally
            {
                gear.OwnerNotice -= Noticed;
            }

            Assert.AreEqual("You need a tank in your suit storage!", notice, "With no tank to burn it says so, as /tg/'s");
            Assert.IsFalse(gear.JetpackOn, "And stays off");

            GasTankItemExtension fuel = Wear(OxygenTank, ContainerType.SuitStorage).GetComponent<GasTankItemExtension>();
            Assert.IsNotNull(fuel, "Suit storage takes the oxygen tank under the suit");
            float full = fuel.Contents.TotalMoles;
            Slot(switches.Jetpack).Activate();
            yield return WaitFor(() => gear.JetpackOn && Slot(switches.Jetpack).IsActive, "the slot switches the jetpack on");
            Assert.AreEqual(EvaGearController.JetpackMolesPerTile, full - fuel.Contents.TotalMoles, 1e-4f, "Switching it on burns 0.01 mol of the tank");
            gear.ServerJetpackFlew(2.5f);
            Assert.AreEqual(3f * EvaGearController.JetpackMolesPerTile, full - fuel.Contents.TotalMoles, 1e-4f, "Each whole tile flown burns 0.01 mol more");
            JetpackVisuals jet = Body.GetComponent<JetpackVisuals>();
            yield return WaitFor(() => jet.FlameLength > 0.05f, "on a deck too, small pilot flames show it is on");
            Assert.Less(jet.FlameLength, 0.2f, "Only pilot flames: it does not burn standing on a deck");

            Assert.IsTrue(gear.ServerSetHelmet(true), "The hardsuit deploys its integrated helmet");
            yield return WaitFor(() => Slot(switches.HelmetLight) != null, "the helmet puts Helmet light on the bar");
            Assert.IsFalse(lamp.IsShining, "The lamp starts off");
            Slot(switches.HelmetLight).Activate();
            yield return WaitFor(() => gear.HelmetLightOn && Slot(switches.HelmetLight).IsActive, "the slot switches the lamp on");
            yield return WaitFor(() => lamp.IsShining, "the lamp shines from the head");
            Assert.IsNotNull(lamp.Lamp.transform.parent, "It hangs on the head bone");
            Assert.IsTrue(lamp.Lamp.transform.IsChildOf(Body.transform), "On this body's head");
            yield return WaitFor(() => lamp.Lamp.intensity > 10f, "it fades up to a real light", 1f);
            Assert.That(lamp.Lamp.intensity, Is.InRange(10f, 30f), "A real light, weaker than the flashlight's 35");
            Assert.Less(lamp.Lamp.range, 9f, "Reaching less far than the flashlight's 9 m");
            Transform head = Body.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Head);
            Vector3 offset = Body.transform.InverseTransformVector(lamp.Lamp.transform.position - head.position);
            Assert.Less(offset.magnitude, 0.35f, $"It sits on the helmet (offset from the head, body space: {offset})");
            Assert.Greater(offset.z, 0.05f, $"On the front of the helmet, not the back (offset {offset})");
            Assert.That(Vector3.Dot(lamp.Lamp.transform.forward, Body.transform.forward), Is.GreaterThan(0.6f),
                "It shines ahead of the wearer, not up, down or back");

            Assert.IsTrue(gear.ServerSetHelmet(false), "The helmet retracts");
            yield return WaitFor(() => !gear.HelmetLightOn && Slot(switches.HelmetLight) == null, "retracting the helmet puts its lamp out and takes its slot");
            yield return WaitFor(() => !lamp.IsShining, "the lamp goes dark");
            Assert.IsTrue(gear.JetpackOn, "The jetpack belongs to the suit, which is still on");

            ItemLifecycle.ServerReleaseInPlace(fuel.GetComponent<Item>());
            yield return WaitFor(() => !gear.JetpackOn, "taking the tank out of suit storage switches the jetpack off");
            fuel = Wear(OxygenTank, ContainerType.SuitStorage).GetComponent<GasTankItemExtension>();
            Assert.IsTrue(gear.ServerSetJetpack(true), "A new tank lets it back on");
            fuel.ServerDraw(fuel.Contents.TotalMoles - 1.5f * EvaGearController.JetpackMolesPerTile, MatterAccount.Admin);
            gear.ServerJetpackFlew(1f);
            Assert.IsTrue(gear.JetpackOn, "One more tile's gas is left");
            gear.ServerJetpackFlew(1f);
            Assert.IsFalse(gear.JetpackOn, "A tank that cannot pay for the next tile switches it off");
            Assert.IsFalse(gear.ServerSetJetpack(true), "Nor will it switch on with less than a tile's gas");

            Wear(OxygenTank, ContainerType.SuitStorage);
            Assert.IsTrue(gear.ServerSetJetpack(true), "A full tank again");

            ItemLifecycle.ServerReleaseInPlace(suit);
            yield return WaitFor(() => !gear.JetpackOn && Slot(switches.Jetpack) == null, "taking the suit off switches the jetpack off and takes its slot");
            yield return WaitFor(() => jet.FlameLength == 0f, "and its flames go out");
        }

        // Guards: a suit's helmet sweeps on from the back of the head instead of appearing, and back off before it hides: its worn materials carry the station shader's sweep for the sweep's length and get their own back after, and the hair, mask, glasses and headset under it take the sweep the other way round so none pokes through the shell (armor §3; ClothSweep, ClothesDisplayer, StationFlat.hlsl _SWEEP_REVEAL) · Not cheaper because: the sweep starts from the synced worn list on a live client body
        [UnityTest]
        public IEnumerator SuitHelmet_SweepsOnAndOff()
        {
            EvaGearController gear = Body.GetComponent<EvaGearController>();
            ClearSlot(ContainerType.Head);
            Item suit = Wear(Hardsuit, ContainerType.ExoSuit);
            yield return WaitFor(() => gear.HelmetAvailable, "the suit offers its helmet");
            yield return Hold(1.2f);

            // Stands in for hair: a body spawned for a test may have none, and what matters is the socket it hangs under.
            Transform head = Body.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.Head);
            Transform socket = Body.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "HairSocket");
            GameObject socketObject = null;
            if (socket == null)
            {
                socketObject = new GameObject("HairSocket");
                socket = socketObject.transform;
                socket.SetParent(head, false);
            }

            GameObject hairObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(hairObject.GetComponent<Collider>());
            hairObject.transform.SetParent(socket, false);
            hairObject.transform.localScale = Vector3.one * 0.15f;
            MeshRenderer hair = hairObject.GetComponent<MeshRenderer>();

            // The suit's helmet hides these too, so they must go with its sweep, whatever they are worn on.
            Item mask = Wear(GasMask, ContainerType.Mask);
            Item glasses = Wear(Sunglasses, ContainerType.Glasses);
            Item headset = Wear(Headset, ContainerType.EarLeft);
            Dictionary<ClothType, SkinnedMeshRenderer> underneath = new();
            foreach (ClothType type in new[] { ClothType.Mask, ClothType.Glasses, ClothType.EarLeft })
            {
                ClothedBodyPart part = Body.GetComponentsInChildren<ClothedBodyPart>(true).Single(candidate => candidate.Type == type);
                yield return WaitFor(() => part.gameObject.activeSelf, $"the {type} shows on the body");
                underneath[type] = part.GetComponent<SkinnedMeshRenderer>();
            }

            // An asset material, as hair wears: the sweep keeps its copy for good, so it must outlive the test.
            hair.sharedMaterial = underneath[ClothType.Mask].sharedMaterial;
            Assert.IsFalse(hair.forceRenderingOff, "The hair shows before the helmet");

            Assert.IsTrue(underneath.Values.All(renderer => !renderer.forceRenderingOff && !SweepsOut(renderer)), "They show before the helmet");

            bool SweepsOut(Renderer renderer) => renderer.sharedMaterials.Any(material => material != null && material.IsKeywordEnabled("_SWEEP_REVEAL"));
            bool KeepsWhatTheSweepHasNotReached(Renderer renderer)
            {
                MaterialPropertyBlock block = new();
                renderer.GetPropertyBlock(block);
                if (block.GetVector("_SweepBack").w < 0f) return true;
                for (int slot = 0; slot < renderer.sharedMaterials.Length; slot++)
                {
                    renderer.GetPropertyBlock(block, slot);
                    if (block.GetVector("_SweepBack").w < 0f) return true;
                }

                return false;
            }

            string Describe(ClothType type) => $"{type} ({string.Join(", ", underneath[type].sharedMaterials.Select(material => material == null ? "null" : material.name + " " + material.shader.name))})";

            // Only the helmet's own part: the hair and the clothes it covers sweep too.
            SkinnedMeshRenderer Sweeping() => Body.GetComponentsInChildren<ClothedBodyPart>(true)
                .Where(part => part.Type == ClothType.Head)
                .Select(part => part.GetComponent<SkinnedMeshRenderer>())
                .FirstOrDefault(renderer => SweepsOut(renderer));

            Assert.IsTrue(gear.ServerSetHelmet(true), "The helmet deploys");
            yield return WaitFor(() => Sweeping() != null, "it sweeps on rather than appearing", 1f);
            SkinnedMeshRenderer helmet = Sweeping();
            Assert.IsTrue(SweepsOut(hair) && KeepsWhatTheSweepHasNotReached(hair), "The hair sweeps out with it, kept where the helmet has not reached");
            Assert.IsFalse(hair.forceRenderingOff, "Shown meanwhile, not hidden before the helmet is there");
            foreach (ClothType type in underneath.Keys)
            {
                Assert.IsTrue(SweepsOut(underneath[type]) && KeepsWhatTheSweepHasNotReached(underneath[type]),
                    $"The {Describe(type)} sweeps out with it too");
                Assert.IsFalse(underneath[type].forceRenderingOff, $"The {type} shows meanwhile");
            }

            yield return WaitFor(() => Sweeping() == null, "the sweep ends", 2f);
            Assert.IsFalse(SweepsOut(hair), "The hair has its own material back");
            Assert.IsTrue(hair.forceRenderingOff, "And the helmet on it hides it");
            foreach (ClothType type in underneath.Keys)
            {
                Assert.IsFalse(SweepsOut(underneath[type]), $"The {type} has its own materials back");
                Assert.IsTrue(underneath[type].forceRenderingOff, $"And the helmet on it hides the {type}");
            }

            Assert.IsTrue(helmet.gameObject.activeInHierarchy, "And the helmet is on");
            Assert.IsFalse(SweepsOut(helmet), "With its own materials back");

            Assert.IsTrue(gear.ServerSetHelmet(false), "The helmet retracts");
            yield return WaitFor(() => Sweeping() == helmet, "it sweeps back off, still shown meanwhile", 1f);
            Assert.IsTrue(SweepsOut(hair) && KeepsWhatTheSweepHasNotReached(hair), "The hair comes back behind it, not all at once");
            Assert.IsFalse(hair.forceRenderingOff, "Shown again, where the helmet has left");
            foreach (ClothType type in underneath.Keys)
            {
                Assert.IsTrue(SweepsOut(underneath[type]) && KeepsWhatTheSweepHasNotReached(underneath[type]),
                    $"The {type} comes back behind it too");
                Assert.IsFalse(underneath[type].forceRenderingOff, $"The {type} shows again, where the helmet has left");
            }

            yield return WaitFor(() => !helmet.gameObject.activeInHierarchy, "then it is gone", 2f);
            Assert.IsFalse(SweepsOut(hair), "The hair has its own material back");
            Assert.IsFalse(hair.forceRenderingOff, "And shows all over");
            foreach (ClothType type in underneath.Keys)
            {
                Assert.IsFalse(SweepsOut(underneath[type]), $"The {type} has its own materials back");
                Assert.IsFalse(underneath[type].forceRenderingOff, $"And shows all over");
                Assert.IsTrue(underneath[type].gameObject.activeSelf, $"Still worn");
            }

            Assert.IsFalse(SweepsOut(helmet), "Its body part keeps no sweep for the next thing worn there");
            suit.Delete();
            mask.Delete();
            glasses.Delete();
            headset.Delete();
            hairObject.Dispose(true);
            if (socketObject != null) socketObject.Dispose(true);
        }

        // Guards: the Engineering hardsuit slows its wearer and keeps radiation out only with its helmet on, and has no jetpack (armor §3; SlowdownItemExtension, RadiationProtection) · Not cheaper because: the helmet is an item the suit deploys into a live body's head slot
        [UnityTest]
        public IEnumerator EngineeringHardsuit_KeepsRadiationOutWithItsHelmet()
        {
            EvaGearController gear = Body.GetComponent<EvaGearController>();
            BodyRadiation radiation = Body.GetComponent<BodyRadiation>();
            HumanoidLivingController movement = Body.GetComponent<HumanoidLivingController>();
            ClearSlot(ContainerType.Head);
            ClearSlot(ContainerType.ExoSuit);
            Assert.AreEqual(1f, movement.GearSpeedFactor, "Nothing worn holds the body back");
            Item suit = Wear(EngineerHardsuit, ContainerType.ExoSuit);
            yield return WaitFor(() => gear.HelmetAvailable, "the suit offers its helmet");
            Assert.AreEqual(HealthConstants.HardsuitSpeedFactor, movement.GearSpeedFactor, "The suit is heavy");
            Assert.AreEqual(HealthConstants.HardsuitSpeedFactor, movement.LocomotionPlaybackRate, 0.001f, "The gait slows with the body");
            Assert.IsFalse(gear.JetpackAvailable, "No jetpack is built into it");
            Assert.IsFalse(radiation.IsProtected(), "The suit alone leaves the head open");

            Assert.IsTrue(gear.ServerSetHelmet(true), "The helmet deploys");
            yield return WaitFor(() => radiation.IsProtected(), "with the helmet on, every part of the body is covered");

            Assert.IsTrue(gear.ServerSetHelmet(false), "The helmet retracts");
            yield return WaitFor(() => !radiation.IsProtected(), "and the head is open again");
            suit.Delete();
            yield return WaitFor(() => Mathf.Approximately(movement.GearSpeedFactor, 1f), "and the pace comes back with the suit off");
        }

        // Guards: a pulse reaching a body in the Engineering hardsuit sets its geiger clicking, and taking the suit off stops it (armor §3; SuitGeiger) · Not cheaper because: the pulse finds the worn suit through the live scene registry and tile map
        [UnityTest]
        public IEnumerator EngineeringHardsuit_ClicksAtRadiationWhileWorn()
        {
            Item suit = Wear(EngineerHardsuit, ContainerType.ExoSuit);
            SuitGeiger geiger = suit.GetComponent<SuitGeiger>();
            RadiationPulseWorld pulses = new();
            // A chance of 0 reaches the geiger without irradiating anyone.
            void Pulse() => pulses.Pulse(TileCoord.At(Body.transform.position, SubSystems.Get<TileSubSystem>().CurrentMap.MapId),
                1, 0.5f, 0f, 0f, new System.Random(1));

            yield return null;
            Assert.AreEqual(RadiationDanger.None, geiger.Reading, "Quiet without radiation");
            Pulse();
            yield return WaitFor(() => geiger.Reading == RadiationDanger.High, "the worn suit reads the pulse");

            Worn(ContainerType.ExoSuit).Dump();
            yield return WaitFor(() => geiger.Reading == RadiationDanger.None, "off the body it falls silent");
            Pulse();
            Assert.AreEqual(RadiationDanger.None, geiger.Reading, "And reads nothing lying about");
            suit.Delete();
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
        public IEnumerator DeletingWhatABodyWears_LeavesNoBelt()
        {
            Item jumpsuit = Wear(JumpsuitGrey, ContainerType.Jumpsuit);
            Item belt = Wear(Toolbelt, ContainerType.Belt);
            yield return null;

            ItemLifecycle.ServerDeleteContents(Body.gameObject);
            yield return null;
            Assert.IsTrue(jumpsuit == null || !jumpsuit.IsSpawned, "The jumpsuit goes with the body");
            Assert.IsTrue(belt == null || !belt.IsSpawned, "So does the belt that hung on it");
        }

        [UnityTest]
        public IEnumerator TakingOffTheJumpsuit_DropsTheBeltAndThePockets()
        {
            Item jumpsuit = Wear(JumpsuitGrey, ContainerType.Jumpsuit);
            Item belt = Wear(Toolbelt, ContainerType.Belt);
            Assert.AreEqual(Worn(ContainerType.Belt), belt.Container, "A belt goes on over a jumpsuit");
            Item pocketed = Wear(EmergencyTank, ContainerType.Pocket);
            Assert.AreEqual(Worn(ContainerType.Pocket), pocketed.Container, "A pocket takes a small item under a jumpsuit");
            Assert.IsTrue(jumpsuit.Container.CanRemoveItem(jumpsuit), "A worn belt doesn't lock the jumpsuit on");

            Worn(ContainerType.Jumpsuit).RemoveItem(jumpsuit);
            yield return null;
            Assert.IsNull(jumpsuit.Container, "The jumpsuit came off");
            Assert.IsNull(belt.Container, "The belt falls off with the jumpsuit");
            Assert.IsNotNull(belt.GetComponent<PlacedItemObject>(), "and lies on the map, as anything dropped does");
            Assert.IsTrue(Worn(ContainerType.Belt).Empty);
            Assert.IsNull(pocketed.Container, "What was in the pocket falls out with it");
            Assert.IsFalse(Worn(ContainerType.Pocket).CanContainItem(pocketed), "and there is no pocket to put it back in");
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
            Assert.IsFalse(gear.ServerSetHelmet(true), "A worn hat blocks deploying the integrated helmet");
            Assert.IsFalse(gear.HelmetOn);

            cap.Delete();
            Assert.IsTrue(gear.ServerSetHelmet(true), "With the head free, the integrated helmet deploys");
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

            Assert.IsTrue(gear.ServerSetHelmet(false), "Helmet retracts cleanly");
            yield return WaitFor(() => !gear.HelmetOn && head.Empty, "retracting frees the head slot");

            Assert.IsTrue(gear.ServerSetHelmet(true), "Helmet redeploys into the free head slot");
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
