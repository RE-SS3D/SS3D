using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a brute hit taking an arm into Severe empties that arm's hand and only that hand, and a Downed body keeps
    // what it holds (health.md §4–§5, health GitBook parity plan slice 3) · Not cheaper because: ArmDropTests covers the
    // mask; the drop itself runs through the server snapshot publish, Hands and the container dump on a spawned body
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Combat)]
    public class ArmWoundScenarios : ScenarioFixture
    {
        private const string Stechkin = "bafabc47401d80ecf9713c038311eeec";

        private static readonly BodyZone[] CenterMass = { BodyZone.Chest, BodyZone.Groin };

        /// <summary>Seconds for pending pain to become shock: the build window plus a tick of slack.</summary>
        private const float SettleSeconds = HealthConstants.ShockBuildSeconds + 1.5f;

        [UnityTest]
        public IEnumerator ThreePistolRoundsToTheRightArm_EmptyTheRightHand_TheLeftKeepsItsGun()
        {
            Entity dummy = SpawnDummy();
            yield return Undress(dummy);
            HumanHealthController health = dummy.GetComponentInChildren<HumanHealthController>();
            Hands hands = dummy.GetComponent<Hands>();
            Hand right = TwoHandedWeaponRules.FindHand(hands, HandSide.Right);
            Hand left = TwoHandedWeaponRules.FindHand(hands, HandSide.Left);
            Arm(right, dummy);
            Arm(left, dummy);
            yield return Hold(0.3f);

            ShootArm(health, 2);
            yield return null;
            Assert.IsFalse(right.IsEmpty(), "Two rounds leave the arm under Severe: the gun stays");

            ShootArm(health, 1);
            yield return null;
            AssertSevereNotDisabled(health);
            Assert.IsTrue(right.IsEmpty(), "The wounded arm's hand drops its gun");
            Assert.IsFalse(left.IsEmpty(), "The other hand keeps its gun");
        }

        [UnityTest]
        public IEnumerator DownedDummy_KeepsItsGun_WhenTheArmGoesSevere()
        {
            // The blood it spills warms the room's air.
            ChangesRoom = true;
            Entity dummy = SpawnDummy();
            yield return Undress(dummy);
            HumanHealthController health = dummy.GetComponentInChildren<HumanHealthController>();
            Hand right = TwoHandedWeaponRules.FindHand(dummy.GetComponent<Hands>(), HandSide.Right);
            Arm(right, dummy);
            yield return Hold(0.3f);

            for (int i = 0; i < 7; i++)
            {
                RangedHitEffects.ServerApplyLivingHit(RangedWeaponProfile.M4, health, CenterMass[i % CenterMass.Length]);
            }

            yield return WaitFor(() => health.Snapshot.State == HealthState.Downed, "seven M4 rounds put the dummy down", SettleSeconds);
            Assert.IsFalse(right.IsEmpty(), "Going Downed keeps the gun");

            ShootArm(health, 3);
            yield return null;
            AssertSevereNotDisabled(health);
            Assert.IsFalse(right.IsEmpty(), "A Downed body keeps what it holds");
        }

        /// <summary>The arm is Severe but not Disabled, so a drop comes from the Severe crossing alone.</summary>
        private static void AssertSevereNotDisabled(HumanHealthController health)
        {
            Assert.GreaterOrEqual(health.GetZoneBruteFraction(BodyZone.RightArm),
                HealthConstants.SevereThreshold / HealthConstants.DisabledThreshold, "Three pistol rounds take the arm to Severe");
            Assert.IsFalse(health.Snapshot.IsZoneDisabled(BodyZone.RightArm), "but not to Disabled");
        }

        private static void ShootArm(HumanHealthController health, int rounds)
        {
            for (int i = 0; i < rounds; i++)
            {
                RangedHitEffects.ServerApplyLivingHit(RangedWeaponProfile.Stechkin, health, BodyZone.RightArm);
            }
        }

        private static void Arm(Hand hand, Entity dummy)
        {
            Item gun = SubSystems.Get<ItemSubSystem>().SpawnItem(Stechkin, dummy.transform.position, Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(gun), $"The Stechkin goes in the {hand.Side} hand");
        }

        private Entity SpawnDummy()
        {
            var spawn = new Vector3(0f, Body.transform.position.y, ScenarioAtmos.MainRoom.yMin + 1f);
            return SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(spawn, Quaternion.identity);
        }

        /// <summary>Takes off the dummy's security jumpsuit, which is armor: the rounds are for a bare body.</summary>
        private static IEnumerator Undress(Entity dummy)
        {
            yield return Hold(0.5f);
            foreach (Item worn in dummy.GetComponent<HumanInventory>().Containers
                .Where(container => container.ContainerType == ContainerType.Jumpsuit)
                .SelectMany(container => container.Items).ToList())
            {
                worn.Delete();
            }

            yield return Hold(0.3f);
        }
    }
}
