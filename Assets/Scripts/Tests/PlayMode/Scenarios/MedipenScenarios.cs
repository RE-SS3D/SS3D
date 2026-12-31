using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Chemistry;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Entities.Shoving;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.ScreenEffects;
using SS3D.Systems.Substances;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a medipen used in hand empties into its holder's blood, one clicked on someone else into theirs, and a spent one
    // does nothing more; the player it went into sees the rush, for a second and a half, and the needle gets to the spot; a shove with
    // the pen in hand isn't a jab, a reach right after one goes its own way, and a frozen pen says it is frozen (chemistry §9) · Not
    // cheaper because: the dose comes from the real prefab and goes through the server interaction pipeline into a live body's blood
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Medical)]
    public class MedipenScenarios : ScenarioFixture
    {
        private const string Use = nameof(UseMedipenInteraction);

        private Entity _onTheFloor;

        private Hand Hand => Body.GetComponent<Hands>().SelectedHand;

        private InteractionController Controller => Body.GetComponent<InteractionController>();

        [UnityTest]
        public IEnumerator AMedipen_InjectsItsHolder_ThenIsSpent()
        {
            Medipen pen = HoldPen();
            yield return Hold(0.3f);
            ushort epinephrine = pen.Dose.Entries.Single().Reagent;
            Assert.AreEqual(10f, pen.Dose.CurrentVolumeMl, 0.01f, "it comes loaded");
            float before = InBlood(Body, epinephrine);
            Mesh loaded = pen.GetComponent<MeshFilter>().sharedMesh;
            Assert.IsNull(Controller.RunInteractionForTesting(pen.gameObject, pen.transform.position, Use, IntentType.Help));
            yield return WaitFor(() => pen.Dose.IsEmpty, "all of it goes in at once");
            Assert.Less(pen.GetComponent<MeshFilter>().sharedMesh.bounds.min.z, loaded.bounds.min.z - 0.03f, "it looks used, its needle out");
            Assert.Greater(InBlood(Body, epinephrine), before + 8f, "into the holder's blood");
            yield return WaitFor(() => Rush > 0.5f, "their screen shows it", 1f);
            yield return Hold(InjectionRush.Seconds + 0.2f);
            Assert.AreEqual(0f, Rush, "and lets go of it");
            Assert.IsNotNull(Controller.RunInteractionForTesting(pen.gameObject, pen.transform.position, Use, IntentType.Help), "a spent pen does nothing");
        }

        [UnityTest]
        public IEnumerator AMedipen_ClickedOnSomeoneElse_InjectsThem()
        {
            Entity other = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
                Body.transform.position + (Body.transform.forward * 0.8f), Quaternion.identity);
            Medipen pen = HoldPen();
            yield return Hold(0.5f);
            ushort epinephrine = pen.Dose.Entries.Single().Reagent;
            Vector3 chest = other.transform.position + (Vector3.up * 1.2f);
            Assert.AreEqual(Use, Controller.ClickForTesting(other.gameObject, chest), "a plain click injects");
            Assert.IsNull(Controller.RunInteractionForTesting(other.gameObject, chest, Use, IntentType.Help));
            float nearest = float.PositiveInfinity;
            for (float until = Time.time + 1f; Time.time < until;)
            {
                yield return null;
                nearest = Mathf.Min(nearest, Vector3.Distance(pen.transform.TransformPoint(pen.TipLocal), chest));
            }

            Assert.Less(nearest, 0.06f, "the needle gets to the spot clicked");
            Assert.IsTrue(pen.Dose.IsEmpty, "the pen empties");
            Assert.Greater(InBlood(other, epinephrine), 8f, "into them");
            Assert.Less(InBlood(Body, epinephrine), 0.1f, "and not its holder");
            Assert.AreEqual(0f, Rush, "whose screen shows nothing");
        }

        [UnityTest]
        public IEnumerator AMedipen_ForSomeoneOnTheFloor_IsBroughtDownToThem()
        {
            Medipen pen = HoldPen();
            yield return SomeoneOnTheFloor();
            Entity other = _onTheFloor;
            Vector3 spot = other.GetComponent<HumanoidRigReferences>().Chest.position;
            Assert.IsNull(Controller.RunInteractionForTesting(other.gameObject, spot, Use, IntentType.Help));
            float nearest = float.PositiveInfinity;
            float off = 180f;
            for (float until = Time.time + 1.2f; Time.time < until;)
            {
                yield return null;
                Vector3 tip = pen.transform.TransformPoint(pen.TipLocal);
                if (Vector3.Distance(tip, spot) < nearest)
                {
                    (nearest, off) = (Vector3.Distance(tip, spot), Vector3.Angle(tip - pen.transform.position, spot - pen.transform.position));
                }
            }

            Assert.Less(nearest, 0.06f, "the needle gets to the spot clicked");
            Assert.Less(off, 25f, "pointing at it");
        }

        [UnityTest]
        public IEnumerator AShoveWithAPenInHand_IsNoJab()
        {
            Entity other = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
                Body.transform.position + (Body.transform.forward * 0.8f), Quaternion.identity);
            Medipen pen = HoldPen();
            yield return Hold(0.5f);
            yield return Shove(other, other.transform.position + (Vector3.up * 1.2f));
            FishNet.InstanceFinder.ServerManager.Despawn(other.NetworkObject);
            yield return Hold(1f);

            yield return SomeoneOnTheFloor();
            yield return Shove(_onTheFloor, _onTheFloor.GetComponent<HumanoidRigReferences>().Chest.position);
            Assert.IsFalse(pen.Dose.IsEmpty, "nothing was injected");
        }

        [UnityTest]
        public IEnumerator AReachRightAfterAJab_GoesWhereItIsFor()
        {
            HoldPen();
            yield return SomeoneOnTheFloor();
            Vector3 spot = _onTheFloor.GetComponent<HumanoidRigReferences>().Chest.position;
            Assert.IsNull(Controller.RunInteractionForTesting(_onTheFloor.gameObject, spot, Use, IntentType.Help));
            yield return WaitFor(() => Procedural.Combat.BendsTo, "the body bends down to them", 1f);
            yield return Hold(0.6f);

            // As a move into an open crate does (StorageMoveView).
            HumanoidReachIk reach = Body.GetComponent<HumanoidReachIk>();
            Vector3 crate = Body.transform.position - Body.transform.forward + (Vector3.up * 0.8f);
            Assert.IsTrue(reach.Reach(crate, reach.ReachesWithRightHand, 0.3f));
            for (float until = Time.time + 0.4f; Time.time < until;)
            {
                yield return null;
                Assert.Less(Vector3.Distance(reach.Target, crate), 0.01f, "the hand goes back to the patient");
                Assert.IsFalse(Procedural.Combat.BendsTo, "the body still bends down to them");
            }
        }

        [UnityTest]
        public IEnumerator AFrozenMedipen_GivesNothing_AndSaysWhy()
        {
            Medipen pen = HoldPen();
            yield return Hold(0.3f);
            typeof(SubstanceContainer).GetMethod("AddHeat", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(float) }, null)
                .Invoke(pen.Dose, new object[] { -1e6f });
            Assert.IsFalse(pen.Dose.HasLoose, "the dose froze");
            string line = null;
            void Heard(InteractionNarration narration) => line = narration.Key;
            InteractionNarration.ServerNarrated += Heard;
            try
            {
                Assert.IsNull(Controller.RunInteractionForTesting(pen.gameObject, pen.transform.position, Use, IntentType.Help));
                yield return WaitFor(() => line != null, "the holder is told why not", 2f);
            }
            finally
            {
                InteractionNarration.ServerNarrated -= Heard;
            }

            Assert.AreEqual(PourLines.IsFrozen, line);
            Assert.AreEqual(10f, pen.Dose.CurrentVolumeMl, 0.01f, "and it all stays in the pen");
        }

        /// <summary>Shoves them, and the body neither points the pen nor crouches to hold it there.</summary>
        private IEnumerator Shove(Entity other, Vector3 spot)
        {
            Assert.IsNull(Controller.RunInteractionForTesting(other.gameObject, spot, nameof(ShoveInteraction), IntentType.Help));
            for (float until = Time.time + 1.2f; Time.time < until;)
            {
                yield return null;
                Assert.AreEqual(0f, Procedural.Combat.Standoff, "the pen is held to them");
                Assert.IsFalse(Procedural.Combat.BendsTo, "the body crouches to them with it");
            }
        }

        /// <summary>Someone in crit on the floor beside the body: <see cref="_onTheFloor"/>.</summary>
        private IEnumerator SomeoneOnTheFloor()
        {
            _onTheFloor = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
                Body.transform.position + (Body.transform.forward * 1.1f), Quaternion.LookRotation(-Body.transform.forward));
            yield return Hold(0.3f);
            _onTheFloor.GetComponent<HumanHealthController>().TickHealth(toxinIntake: HealthConstants.CriticalToxinConcentration + 5f);
            yield return Hold(3f);
            TestHelpers.StandBeside(Body, _onTheFloor, 0.8f);
            yield return Hold(0.5f);
        }

        private ProceduralHumanoidAnimator Procedural => Body.GetComponent<ProceduralHumanoidAnimator>();

        private static float Rush => SubSystems.Get<ScreenEffectsSubSystem>().TryGetComponent(out InjectionRushView view) ? view.Shown : 0f;

        private Medipen HoldPen()
        {
            EmptyHands(Body);
            return SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.EpinephrineMedipen, Hand.Container).GetComponent<Medipen>();
        }

        private static float InBlood(Entity body, ushort reagent) =>
            body.GetComponent<BodyReagents>().Blood.Where(entry => entry.Reagent == reagent).Sum(entry => entry.VolumeMl);
    }
}
