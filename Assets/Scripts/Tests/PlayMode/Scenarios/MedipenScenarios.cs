using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Chemistry;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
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
    // does nothing more; the player it went into sees the rush, for a second and a half, and the needle gets to the spot (chemistry §9) · Not cheaper because: the dose comes from the real prefab and goes through the server
    // interaction pipeline into a live body's blood
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Medical)]
    public class MedipenScenarios : ScenarioFixture
    {
        private const string Use = nameof(UseMedipenInteraction);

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
            Entity other = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
                Body.transform.position + (Body.transform.forward * 1.1f), Quaternion.LookRotation(-Body.transform.forward));
            Medipen pen = HoldPen();
            yield return Hold(0.3f);
            other.GetComponent<HumanHealthController>().TickHealth(toxinIntake: HealthConstants.CriticalToxinConcentration + 5f);
            yield return Hold(3f);
            TestHelpers.StandBeside(Body, other, 0.8f);
            yield return Hold(0.5f);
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
