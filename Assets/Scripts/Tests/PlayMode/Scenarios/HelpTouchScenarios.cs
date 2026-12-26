using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a plain Help click with an empty hand hugs someone standing and shakes someone knocked down, who then gets up
    // sooner (health.md §4, HelpTouchInteraction) · Not cheaper because: the click's choice reads the spawned body's
    // presentation, and the knockdown runs on Ragdoll's own server timer
    [Category(TestCategories.Scenarios)]
    public class HelpTouchScenarios : ScenarioFixture
    {
        private const float KnockdownSeconds = 9f;

        [UnityTest]
        public IEnumerator APlainClickHugsSomeoneStanding_AndShakesSomeoneKnockedDownBackUp()
        {
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
                Body.transform.position + (Body.transform.forward * 0.8f), Quaternion.identity);
            yield return Hold(0.5f);
            EmptyHands(Body);
            InteractionController helper = Body.GetComponent<InteractionController>();
            Ragdoll ragdoll = dummy.GetComponent<Ragdoll>();
            List<string> lines = new();
            Action<InteractionNarration> heard = narration => lines.Add(narration.Key);
            InteractionNarration.ServerNarrated += heard;
            try
            {
                Vector3 chest = dummy.transform.position + (Vector3.up * 1.2f);
                Assert.IsNull(helper.RunInteractionForTesting(dummy.gameObject, chest, "HelpTouchInteraction", IntentType.Help));
                Assert.AreEqual("HelpTouchInteraction", helper.ClickForTesting(dummy.gameObject, chest), "a plain click runs it");
                yield return WaitFor(() => lines.Contains(HelpTouchRules.HugLine), "the hug lands", 2f);

                yield return Hold(HelpTouchRules.RecoverySeconds + 0.2f);
                ragdoll.ServerKnockdownAtLeast(KnockdownSeconds);
                yield return Hold(1f);
                Assert.IsTrue(ragdoll.IsKnockedDown, "down for a while yet");
                Assert.IsNull(helper.RunInteractionForTesting(dummy.gameObject, ragdoll.transform.position + (Vector3.up * 0.2f),
                    "HelpTouchInteraction", IntentType.Help));
                yield return WaitFor(() => lines.Contains(HelpTouchRules.ShakeLine), "the shake lands", 2f);
                yield return WaitFor(() => !ragdoll.IsKnockedDown, "the shaken body gets up early",
                    KnockdownSeconds - HelpTouchRules.ShakeSeconds);
                // Its body shows no touch until it stands (PR 2035's review). The hand's own wait is over by now.
                Assert.IsTrue(ragdoll.IsGettingUp, "it takes a moment to stand");
                Assert.AreNotEqual("HelpTouchInteraction", helper.ClickForTesting(dummy.gameObject, dummy.transform.position + (Vector3.up * 1.2f)),
                    "nobody is hugged while they get up");
                yield return WaitFor(() => !ragdoll.IsGettingUp, "it stands", 8f);
                Assert.AreEqual("HelpTouchInteraction", helper.ClickForTesting(dummy.gameObject, dummy.transform.position + (Vector3.up * 1.2f)),
                    "and can be hugged again");
            }
            finally
            {
                InteractionNarration.ServerNarrated -= heard;
            }
        }

        // Guards: a shake takes the time off a body playing dead, which then stood up and gave itself away (PR 2035's review)
        // · Not cheaper because: the knockdown and the hold run on two components' own server updates
        [UnityTest]
        public IEnumerator SomeonePlayingDeadStaysDownWhenShaken()
        {
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
                Body.transform.position + (Body.transform.forward * 0.8f), Quaternion.identity);
            yield return Hold(0.5f);
            EmptyHands(Body);
            InteractionController helper = Body.GetComponent<InteractionController>();
            Ragdoll ragdoll = dummy.GetComponent<Ragdoll>();
            FallDownAction fall = dummy.GetComponent<FallDownAction>();
            bool shaken = false;
            Action<InteractionNarration> heard = narration => shaken |= narration.Key == HelpTouchRules.ShakeLine;
            InteractionNarration.ServerNarrated += heard;
            try
            {
                fall.ServerToggle();
                yield return Hold(FallDownAction.MinSeconds + 0.5f);
                Assert.IsTrue(fall.StaysDown && ragdoll.IsKnockedDown, "it lies there by choice");
                Assert.IsNull(helper.RunInteractionForTesting(dummy.gameObject, ragdoll.transform.position + (Vector3.up * 0.2f),
                    "HelpTouchInteraction", IntentType.Help));
                yield return WaitFor(() => shaken, "the shake lands", 2f);
                yield return Hold(1f);
                Assert.IsTrue(fall.StaysDown && ragdoll.IsKnockedDown, "the shake doesn't give it away");
            }
            finally
            {
                InteractionNarration.ServerNarrated -= heard;
            }
        }
    }
}
