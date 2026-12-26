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
            }
            finally
            {
                InteractionNarration.ServerNarrated -= heard;
            }
        }
    }
}
