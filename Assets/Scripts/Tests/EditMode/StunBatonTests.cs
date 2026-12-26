using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Tests;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The stun baton (combat.md §5, /tg/ <c>/obj/item/melee/baton/security</c>): it switches on only with a cell that can
    /// pay for a stun, each stun spends 10 kJ and starts a 2.5 s cooldown, and switched off, flat or cooling down it hits
    /// as a club. The prefab carries the cell slot, a loaded high-capacity cell and the light.
    /// </summary>
    public class StunBatonTests
    {
        private const string StunBatonPrefab = "Assets/Content/WorldObjects/Items/Weapons/StunBaton.prefab";
        private const float StandardCellKwh = 10f / 3600f;
        private const float HighCellKwh = 100f / 3600f;
        private const float Tolerance = 0.000001f;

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
        public void TurningOn_NeedsACellThatHoldsAStunsCharge()
        {
            Assert.AreEqual(StunBatonRefusal.NoCell, StunBatonRules.TurnOnRefusal(false, 0f));
            Assert.AreEqual(StunBatonRefusal.NoCharge, StunBatonRules.TurnOnRefusal(true, StandardCellKwh * 0.5f));
            Assert.AreEqual(StunBatonRefusal.None, StunBatonRules.TurnOnRefusal(true, StandardCellKwh), "a full standard cell is one stun");

            Assert.IsTrue(StunBatonRules.NextOnState(false, true, StandardCellKwh));
            Assert.IsFalse(StunBatonRules.NextOnState(false, true, 0f));
            Assert.IsFalse(StunBatonRules.NextOnState(true, true, HighCellKwh), "a switched-on baton always switches off");
        }

        [Test]
        public void AHit_StunsOnlyWhenOnAndCharged_AndPastTheCooldown()
        {
            float lastStun = 10f;

            Assert.IsTrue(StunBatonRules.HitStuns(true, true, HighCellKwh, false, lastStun + StunBatonRules.CooldownSeconds, lastStun));
            Assert.IsFalse(StunBatonRules.HitStuns(false, true, HighCellKwh, false, 100f, lastStun), "off");
            Assert.IsFalse(StunBatonRules.HitStuns(true, false, 0f, false, 100f, lastStun), "no cell");
            Assert.IsFalse(StunBatonRules.HitStuns(true, true, StandardCellKwh * 0.5f, false, 100f, lastStun), "flat");
            Assert.IsFalse(StunBatonRules.HitStuns(true, true, HighCellKwh, false, lastStun + 1f, lastStun), "cooling down");
            Assert.IsTrue(StunBatonRules.HitStuns(true, true, 0f, true, 100f, lastStun), "an infinite cell always pays");
        }

        [Test]
        public void OnlyASmallCellThatPaysForAStun_Fits()
        {
            Assert.IsTrue(StunBatonRules.Fits(false, StandardCellKwh));
            Assert.IsTrue(StunBatonRules.Fits(false, HighCellKwh));
            Assert.IsFalse(StunBatonRules.Fits(false, StandardCellKwh * 0.5f), "can't pay for one stun");
            Assert.IsFalse(StunBatonRules.Fits(true, 1000f), "a megacell is an APC's battery");
        }

        [Test]
        public void AsAClub_KeepsTheBlow_AndDropsTheStun()
        {
            MeleeWeaponProfile stun = MeleeWeaponProfile.StunBaton;

            MeleeWeaponProfile club = StunBatonRules.AsClub(stun);

            Assert.AreEqual(stun.BruteDamage, club.BruteDamage);
            Assert.AreEqual(stun.BruteType, club.BruteType);
            Assert.AreEqual(stun.WindupSeconds, club.WindupSeconds);
            Assert.AreEqual(0f, club.StaminaDamage);
            Assert.AreEqual(0f, club.KnockdownSeconds);
            Assert.AreNotSame(MeleeAudio.StunHit, MeleeAudio.HitClipsFor(club), "a club hit sounds like a club");
        }

        [Test]
        public void AHighCell_PaysForTenStuns()
        {
            PowerCellItem cell = NewCell(HighCellKwh, HighCellKwh);

            for (int stun = 0; stun < 10; stun++)
            {
                Assert.IsTrue(cell.ServerTryUse(StunBatonRules.HitCostKwh), $"stun {stun + 1}");
            }

            Assert.IsFalse(cell.ServerTryUse(StunBatonRules.HitCostKwh), "the eleventh");
            Assert.IsFalse(StunBatonRules.HasStunCharge(cell.StoredEnergyKwh));
        }

        [Test]
        public void ACellUse_RefusesMoreThanItHolds_AndAnInfiniteCellNeverDrains()
        {
            PowerCellItem cell = NewCell(StandardCellKwh, StandardCellKwh * 0.5f);

            Assert.IsFalse(cell.ServerTryUse(StunBatonRules.HitCostKwh));
            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(StandardCellKwh * 0.5f).Within(Tolerance), "nothing spent");

            PowerCellItem infinite = NewCell(StandardCellKwh, StandardCellKwh);
            PrivateFields.Set(infinite, "_infinite", true);
            Assert.IsTrue(infinite.ServerTryUse(StunBatonRules.HitCostKwh));
            Assert.That(infinite.StoredEnergyKwh, Is.EqualTo(StandardCellKwh).Within(Tolerance));
        }

        [Test]
        public void SwitchingOn_NeedsAChargedCell()
        {
            StunBaton baton = NewBaton();
            baton.ServerToggle(null);
            Assert.IsFalse(baton.IsOn, "no cell");

            PrivateFields.Set(baton, "_cell", NewCell(StandardCellKwh, 0f));
            baton.ServerToggle(null);
            Assert.IsFalse(baton.IsOn, "flat cell");

            PrivateFields.Set(baton, "_cell", NewCell(HighCellKwh, HighCellKwh));
            baton.ServerToggle(null);
            Assert.IsTrue(baton.IsOn);

            baton.ServerToggle(null);
            Assert.IsFalse(baton.IsOn);
        }

        [Test]
        public void AStun_SpendsOneHitsCharge_AndTheNextHitInTheCooldownIsAClub()
        {
            StunBaton baton = NewBaton();
            PowerCellItem cell = NewCell(HighCellKwh, HighCellKwh);
            PrivateFields.Set(baton, "_cell", cell);
            baton.ServerToggle(null);
            MeleeWeaponProfile stun = MeleeWeaponProfile.StunBaton;

            MeleeWeaponProfile first = baton.ServerOnLivingConnect(stun, null, null);
            Assert.AreEqual(stun.KnockdownSeconds, first.KnockdownSeconds, "the first hit stuns");
            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(HighCellKwh - StunBatonRules.HitCostKwh).Within(Tolerance));
            Assert.IsTrue(baton.IsOn, "nine stuns left");

            MeleeWeaponProfile second = baton.ServerOnLivingConnect(stun, null, null);
            Assert.AreEqual(0f, second.KnockdownSeconds, "still charging");
            Assert.AreEqual(stun.BruteDamage, second.BruteDamage);
            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(HighCellKwh - StunBatonRules.HitCostKwh).Within(Tolerance), "a club hit spends nothing");
        }

        [Test]
        public void ASwitchedOffBaton_HitsAsAClub_AndSpendsNothing()
        {
            StunBaton baton = NewBaton();
            PowerCellItem cell = NewCell(HighCellKwh, HighCellKwh);
            PrivateFields.Set(baton, "_cell", cell);

            MeleeWeaponProfile hit = baton.ServerOnLivingConnect(MeleeWeaponProfile.StunBaton, null, null);

            Assert.AreEqual(0f, hit.KnockdownSeconds);
            Assert.AreEqual(0f, hit.StaminaDamage);
            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(HighCellKwh).Within(Tolerance));
        }

        // The swing reads the weapon in the hand when it lands: the same click stuns or clubs by what the baton is then.
        [Test]
        public void ASwing_LandsWhatTheHeldBatonDecidesAtConnect()
        {
            StunBaton baton = NewBaton();
            Item item = baton.gameObject.AddComponent<Item>();
            item.Init("StunBaton", 1f, new List<Trait>());
            PrivateFields.Set(baton, "_cell", NewCell(HighCellKwh, HighCellKwh));
            Hand hand = NewHand();
            Assert.IsTrue(hand.Container.AddItem(item));
            Assert.AreSame(item, hand.ItemInHand);
            MeleeWeaponProfile clicked = MeleeWeaponProfile.StunBaton;

            MeleeWeaponProfile off = MeleeHitInteraction.ResolveLivingConnect(clicked, hand, item, null);
            Assert.AreEqual(0f, off.KnockdownSeconds, "switched off, a club");
            Assert.AreEqual(0f, off.StaminaDamage);
            Assert.AreEqual(clicked.BruteDamage, off.BruteDamage);

            baton.ServerToggle(null);
            MeleeWeaponProfile on = MeleeHitInteraction.ResolveLivingConnect(clicked, hand, item, null);
            Assert.AreEqual(clicked.KnockdownSeconds, on.KnockdownSeconds, "switched on, a stun");
            Assert.AreEqual(clicked.StaminaDamage, on.StaminaDamage);
        }

        [Test]
        public void ASwing_WithAnEmptyHand_LandsTheProfileFromTheClick()
        {
            MeleeWeaponProfile landed = MeleeHitInteraction.ResolveLivingConnect(MeleeWeaponProfile.Fists, NewHand(), null, null);

            Assert.AreEqual(MeleeWeaponProfile.Fists.BruteDamage, landed.BruteDamage);
        }

        // Let go of during the windup (dropped, stowed, moved to the other hand), the baton isn't there to stun: the blow lands
        // as a club, and it spends no charge and starts no cooldown. Before, a dropped baton stunned for free.
        [Test]
        public void ASwing_WhoseBatonWasLetGo_LandsAsAClub_AndSpendsNothing()
        {
            StunBaton baton = NewBaton();
            Item item = baton.gameObject.AddComponent<Item>();
            item.Init("StunBaton", 1f, new List<Trait>());
            PowerCellItem cell = NewCell(HighCellKwh, HighCellKwh);
            PrivateFields.Set(baton, "_cell", cell);
            baton.ServerToggle(null);
            Assert.IsTrue(baton.IsOn);
            MeleeWeaponProfile clicked = MeleeWeaponProfile.StunBaton;

            MeleeWeaponProfile landed = MeleeHitInteraction.ResolveLivingConnect(clicked, NewHand(), item, null);

            Assert.AreEqual(0f, landed.KnockdownSeconds, "no stun without the baton in hand");
            Assert.AreEqual(0f, landed.StaminaDamage);
            Assert.AreEqual(clicked.BruteDamage, landed.BruteDamage, "the blow still lands");
            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(HighCellKwh).Within(Tolerance), "no charge spent");
            Assert.IsFalse(baton.IsRecharging, "no cooldown");
        }

        // The reverse: a live baton put in the hand during another weapon's windup isn't asked, so it spends nothing on a
        // blow it didn't start.
        [Test]
        public void ALiveBatonSwappedInMidSwing_IsntSpentOnTheOtherWeaponsHit()
        {
            StunBaton baton = NewBaton();
            Item item = baton.gameObject.AddComponent<Item>();
            item.Init("StunBaton", 1f, new List<Trait>());
            PowerCellItem cell = NewCell(HighCellKwh, HighCellKwh);
            PrivateFields.Set(baton, "_cell", cell);
            baton.ServerToggle(null);
            Hand hand = NewHand();
            Assert.IsTrue(hand.Container.AddItem(item));
            GameObject crowbarObject = new("StunBatonTestCrowbar");
            _objects.Add(crowbarObject);
            Item crowbar = crowbarObject.AddComponent<Item>();
            crowbar.Init("Crowbar", 1f, new List<Trait>());
            MeleeWeaponProfile clicked = MeleeWeaponProfile.Crowbar;

            MeleeWeaponProfile landed = MeleeHitInteraction.ResolveLivingConnect(clicked, hand, crowbar, null);

            Assert.AreEqual(clicked.BruteDamage, landed.BruteDamage, "the crowbar's blow");
            Assert.AreEqual(clicked.KnockdownSeconds, landed.KnockdownSeconds);
            Assert.That(cell.StoredEnergyKwh, Is.EqualTo(HighCellKwh).Within(Tolerance), "no charge spent");
            Assert.IsFalse(baton.IsRecharging, "no cooldown");
        }

        // The Help stun takes someone alive (/tg/ stuns living mobs only): a living creature, not a dead one.
        [Test]
        public void TheHelpStun_TakesALivingCreature_NotADeadOne()
        {
            GameObject go = new("StunBatonTestCreature");
            _objects.Add(go);
            TestCreature creature = go.AddComponent<TestCreature>();
            Hand hand = NewHand();
            InteractionEvent onCreature = new(hand, creature);

            Assert.IsTrue(BatonStunInteraction.TryResolveVictim(onCreature, hand, out _, out ICreatureHealth found));
            Assert.AreSame(creature, found);

            creature.Dead = true;
            Assert.IsFalse(BatonStunInteraction.TryResolveVictim(onCreature, hand, out _, out _), "a dead creature");
        }

        [Test]
        public void TheHelpStun_NeedsTheBatonSwitchedOn()
        {
            StunBaton baton = NewBaton();
            Item item = baton.gameObject.AddComponent<Item>();
            item.Init("StunBaton", 1f, new List<Trait>());
            PrivateFields.Set(baton, "_cell", NewCell(HighCellKwh, HighCellKwh));
            Hand hand = NewHand();
            Assert.IsTrue(hand.Container.AddItem(item));
            GameObject go = new("StunBatonTestCreature");
            _objects.Add(go);
            TestCreature creature = go.AddComponent<TestCreature>();

            Assert.IsFalse(baton.IsOn);
            Assert.IsFalse(new BatonStunInteraction(baton).CanInteract(new InteractionEvent(hand, creature)));
        }

        [Test]
        public void TakingTheCellOut_SwitchesItOff()
        {
            StunBaton baton = NewBaton();
            PrivateFields.Set(baton, "_cell", NewCell(HighCellKwh, HighCellKwh));
            baton.ServerToggle(null);
            Assert.IsTrue(baton.IsOn);

            // Awake, which subscribes to the slot, doesn't run in EditMode: hand the baton the slot's event itself.
            typeof(StunBaton).GetMethod("HandleSlotChanged", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(baton, new object[] { null, null, null, ContainerChangeType.Remove });

            Assert.IsNull(baton.Cell);
            Assert.IsFalse(baton.IsOn);
        }

        [Test]
        public void TheLastStunsCharge_SwitchesItOff()
        {
            StunBaton baton = NewBaton();
            PowerCellItem cell = NewCell(StandardCellKwh, StandardCellKwh);
            PrivateFields.Set(baton, "_cell", cell);
            baton.ServerToggle(null);

            MeleeWeaponProfile hit = baton.ServerOnLivingConnect(MeleeWeaponProfile.StunBaton, null, null);

            Assert.AreEqual(MeleeWeaponProfile.StunBaton.KnockdownSeconds, hit.KnockdownSeconds, "the one stun lands");
            Assert.IsFalse(baton.IsOn, "nothing left for another");
        }

        [Test]
        public void AMegacell_DoesNotFit()
        {
            StunBaton baton = NewBaton();
            PowerCellItem megacell = NewCell(1f, 1f);
            PrivateFields.Set(megacell, "_isMegacell", true);

            Assert.IsFalse(baton.Fits(megacell));
            Assert.IsTrue(baton.Fits(NewCell(StandardCellKwh, 0f)), "an empty cell still fits, to be charged later");
        }

        [Test]
        public void Examine_SaysOnOrOff_AndTheCharge()
        {
            StunBaton baton = NewBaton();
            List<ExamineSection> empty = new();
            baton.AppendSections(null, empty);
            Assert.AreEqual(2, empty.Count);
            StringAssert.Contains("switched off", empty[0].Text);
            StringAssert.Contains("no power cell", empty[1].Text);

            PrivateFields.Set(baton, "_cell", NewCell(HighCellKwh, HighCellKwh * 0.5f));
            baton.ServerToggle(null);
            List<ExamineSection> loaded = new();
            baton.AppendSections(null, loaded);
            StringAssert.Contains("switched on", loaded[0].Text);
            Assert.AreEqual("It is 50% charged.", ExamineKeywordFormatter.StripTags(loaded[1].Text));
        }

        [Test]
        public void ThePrefab_HasAHiddenUnsavedCellSlot_AndKeepsTheInventoryOut()
        {
            StunBaton baton = LoadPrefab().GetComponent<StunBaton>();

            Assert.IsNotNull(baton, "the prefab carries the StunBaton");
            Assert.IsNotNull(baton.CellSlot);
            Assert.IsTrue(baton.CellSlot.HideItems, "the cell is inside the handle");
            Assert.IsFalse(new SerializedObject(baton.CellSlot).FindProperty("_saveContents").boolValue,
                "the starting cell is packed on spawn, so the slot isn't saved");
            Assert.IsFalse(baton.AllowsStorageAccess);
        }

        [Test]
        public void ThePrefab_StartsWithAHighCell_ThatFits_AndHoldsTenStuns()
        {
            StunBaton baton = LoadPrefab().GetComponent<StunBaton>();
            GameObject starting = (GameObject)new SerializedObject(baton).FindProperty("_startingCell").objectReferenceValue;

            Assert.IsNotNull(starting);
            PowerCellItem cell = starting.GetComponent<PowerCellItem>();
            Assert.IsNotNull(cell);
            Assert.IsTrue(baton.Fits(cell));
            Assert.AreEqual(10, Mathf.FloorToInt((cell.MaxCapacityKwh + PowerCellItem.UseToleranceKwh) / StunBatonRules.HitCostKwh));
        }

        [Test]
        public void ThePrefab_HasAnOrangeLight_OffUntilSwitchedOn_AndAGlowingHead()
        {
            GameObject prefab = LoadPrefab();
            SerializedObject visuals = new(prefab.GetComponent<StunBatonVisuals>());

            Light light = (Light)visuals.FindProperty("_light").objectReferenceValue;
            Assert.IsNotNull(light);
            Assert.IsFalse(light.enabled, "dark until switched on");
            Assert.AreEqual(LightType.Point, light.type);
            Assert.That(light.range, Is.EqualTo(1.5f).Within(Tolerance));
            Assert.Greater(light.color.r, light.color.b, "orange");

            Object headOff = visuals.FindProperty("_headOff").objectReferenceValue;
            Object headOn = visuals.FindProperty("_headOn").objectReferenceValue;
            Assert.IsNotNull(headOff);
            Assert.IsNotNull(headOn);
            Assert.AreNotSame(headOff, headOn);
            MeshRenderer body = (MeshRenderer)visuals.FindProperty("_body").objectReferenceValue;
            int head = visuals.FindProperty("_headMaterialIndex").intValue;
            Assert.IsNotNull(body);
            Assert.AreSame(headOn, body.sharedMaterials[head], "the art's own glowing head; the visuals paint it dark until it's on");
        }

        private static GameObject LoadPrefab()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StunBatonPrefab);
            Assert.IsNotNull(prefab, StunBatonPrefab);
            return prefab;
        }

        private StunBaton NewBaton()
        {
            GameObject go = new("StunBatonTest");
            _objects.Add(go);
            return go.AddComponent<StunBaton>();
        }

        private sealed class TestCreature : MonoBehaviour, ICreatureHealth, IInteractionTarget, IGameObjectProvider
        {
            public bool Dead;

            public bool IsDead => Dead;

            public Transform Root => transform;

            public GameObject GameObject => gameObject;

            public bool ServerApplyHit(in CreatureHit hit) => false;

            public void ServerApplyBlast(float force, Vector3 from)
            {
            }

            public bool CanBurn => false;

            public void ServerBurn(float amount)
            {
            }

            public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => System.Array.Empty<IInteraction>();
        }

        private Hand NewHand()
        {
            GameObject go = new("StunBatonHandTest");
            _objects.Add(go);
            AttachedContainer container = go.AddComponent<AttachedContainer>();
            container.Init(new Vector2Int(1, 1), null);
            PrivateFields.Set(container, "_type", ContainerType.Hand);
            Hand hand = go.AddComponent<Hand>();
            hand.Container = container;
            return hand;
        }

        private PowerCellItem NewCell(float capacityKwh, float storedKwh)
        {
            GameObject go = new("StunBatonCellTest");
            _objects.Add(go);
            PowerCellItem cell = go.AddComponent<PowerCellItem>();
            PrivateFields.Set(cell, "_maxCapacityKwh", capacityKwh);
            cell.ServerSetStoredEnergyKwh(storedKwh);
            return cell;
        }
    }
}
