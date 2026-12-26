using System.Collections;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: two pistols aimed together fire one round each per trigger press, the second right after the first, and a second pistol that leaves its hand in that gap does not fire · Not cheaper because: the second shot is a server coroutine behind the owner's fire RPC, re-checked against the live hands, the dual-wield flag and each gun's own magazine
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Combat)]
    public class DualWieldScenarios : ScenarioFixture
    {
        private const string Stechkin = "bafabc47401d80ecf9713c038311eeec";
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [UnityTest]
        public IEnumerator TwoPistols_AimedTogether_EachSpendARoundAPress()
        {
            SetUpTwoPistols(out Hands hands, out RangedWeaponItemExtension first, out RangedWeaponItemExtension second);
            int firstRounds = first.RoundsRemaining;
            int secondRounds = second.RoundsRemaining;

            yield return Fire();
            yield return Hold(0.5f);

            Assert.AreEqual(firstRounds - 1, first.RoundsRemaining, "the selected pistol fires one round");
            Assert.AreEqual(secondRounds - 1, second.RoundsRemaining, "the other pistol fires one right after it");
            EndScenario(hands);
        }

        [UnityTest]
        public IEnumerator TheSecondPistol_LeavingItsHandBeforeItFires_DoesNotFire()
        {
            SetUpTwoPistols(out Hands hands, out RangedWeaponItemExtension first, out RangedWeaponItemExtension second);
            int firstRounds = first.RoundsRemaining;
            int secondRounds = second.RoundsRemaining;
            Hand offHand = TwoHandedWeaponRules.FindHand(hands, HandSide.Left);

            yield return Fire();
            yield return WaitFor(() => first.RoundsRemaining < firstRounds, "the first shot", 2f);
            offHand.Container.Dump();
            yield return Hold(0.5f);

            Assert.AreEqual(firstRounds - 1, first.RoundsRemaining, "the selected pistol fired");
            Assert.AreEqual(secondRounds, second.RoundsRemaining, "a pistol that left its hand in the gap keeps its round");
            Assert.IsFalse(hands.DualWield, "and the dual wield ended with it");
            EndScenario(hands);
        }

        private void SetUpTwoPistols(out Hands hands, out RangedWeaponItemExtension first, out RangedWeaponItemExtension second)
        {
            EmptyHands(Body);
            hands = Body.GetComponent<Hands>();
            Hand right = TwoHandedWeaponRules.FindHand(hands, HandSide.Right);
            Hand left = TwoHandedWeaponRules.FindHand(hands, HandSide.Left);
            hands.ServerSelectHand(right);
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            Item firstItem = items.SpawnItem(Stechkin, Body.transform.position, Quaternion.identity);
            Item secondItem = items.SpawnItem(Stechkin, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(right.Container.AddItem(firstItem) && left.Container.AddItem(secondItem), "a pistol goes in each hand");
            Assert.IsTrue(hands.ServerSetDualWield(true), "the two pistols are aimed together");
            first = firstItem.GetComponent<RangedWeaponItemExtension>();
            second = secondItem.GetComponent<RangedWeaponItemExtension>();
        }

        /// <summary>
        /// Harm intent with the guns aimed (Ranged: an unaimed gun swings), an aim point ahead (the server fires from the eye), and
        /// the server fire path the trigger reaches.
        /// </summary>
        private IEnumerator Fire()
        {
            InteractionController controller = Body.GetComponent<InteractionController>();
            if (controller.CurrentIntent != IntentType.Harm)
            {
                controller.RequestToggleIntent();
            }

            // The intent's echo re-applies the unaimed stance (Melee), as no right button holds the aim here: ask for the aim once
            // it has landed, and fire once the server has it, so the second shot 0.08 s later is still aimed.
            yield return Hold(0.3f);
            HumanoidBodyStateMachine body = Body.GetComponent<HumanoidBodyStateMachine>();
            body.CmdSetCombatMode(HumanoidCombatMode.Ranged);
            yield return WaitFor(() => body.CombatMode == HumanoidCombatMode.Ranged, "the aimed stance", 2f);
            CombatInteractionNetwork combat = Body.GetComponent<CombatInteractionNetwork>();
            Vector3 target = Body.transform.position + (Body.transform.forward * 3f) + Vector3.up;
            typeof(CombatInteractionNetwork).GetField("_meleeAimPoint", Private).SetValue(combat, SS3D.Systems.Shuttles.GridPoint.At(target));
            typeof(CombatInteractionNetwork).GetField("_hasMeleeAimRay", Private).SetValue(combat, true);
            typeof(CombatInteractionNetwork).GetMethod("CmdRunRangedFire", Private).Invoke(combat, null);
        }

        private void EndScenario(Hands hands)
        {
            hands.ServerSetDualWield(false);
            InteractionController controller = Body.GetComponent<InteractionController>();
            if (controller.CurrentIntent == IntentType.Harm)
            {
                controller.RequestToggleIntent();
            }

            EmptyHands(Body);
        }
    }
}
