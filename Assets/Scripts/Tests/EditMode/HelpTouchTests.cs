using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Health;
using SS3D.Systems.Health.Interactions;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    public class HelpTouchTests
    {
        [TestCase(false, false, HelpTouch.Hug)]
        [TestCase(false, true, HelpTouch.PatHead)]
        [TestCase(true, false, HelpTouch.Shake)]
        [TestCase(true, true, HelpTouch.Shake)]
        public void SomeoneLyingIsShaken_AHeadIsPatted_AnyoneElseIsHugged(bool isLying, bool atHead, HelpTouch expected)
        {
            Assert.AreEqual(expected, HelpTouchRules.Choose(isLying, atHead));
        }

        [Test]
        public void APlainClickDoesWhatTheBodyNeedsFirst()
        {
            HelpTouchInteraction touch = new(HelpTouch.Hug);
            Assert.Less(touch.Priority, ((IInteraction)new CprInteraction()).Priority);
            Assert.Less(touch.Priority, ((IInteraction)new HelpUpInteraction()).Priority);
            Assert.AreEqual(0, InteractionPipeline.DefaultIndex(new List<InteractionEntry> { new(null, touch) }), "but it is a plain click");
        }

        [TestCase(HelpTouch.Hug, InteractionClip.Hug)]
        [TestCase(HelpTouch.PatHead, InteractionClip.PatHead)]
        [TestCase(HelpTouch.Shake, InteractionClip.PickUp)]
        public void EachTouchHasItsGesture(HelpTouch touch, InteractionClip expected)
        {
            Assert.AreEqual(expected, new HelpTouchInteraction(touch).Clip);
        }

        /// <summary>The camera looks down on people: a click just off the head's edge, on the body behind it, still means the head.</summary>
        [TestCase(0.00f, 0.00f, true)]
        [TestCase(0.19f, 0.00f, true)]
        [TestCase(0.00f, 0.19f, true)]
        [TestCase(0.25f, 0.00f, false)]
        [TestCase(0.00f, -0.30f, false)]
        public void AClickByTheHeadIsForTheHead(float across, float up, bool head)
        {
            foreach (float pitch in new[] { 35f, 55f, 80f })
            {
                Quaternion look = Quaternion.Euler(pitch, 30f, 0f);
                Vector3 middle = new(2f, 1.44f, -1f);
                Ray ray = new(middle + (look * new Vector3(across, up, -8f)), look * Vector3.forward);
                Assert.AreEqual(head, HelpTouchRules.PointsAtHead(ray, middle), $"looking down {pitch}");
                Assert.IsFalse(HelpTouchRules.PointsAtHead(new Ray(ray.origin, -ray.direction), middle), "behind the camera");
            }
        }

        [Test]
        public void TheHeadIsWhatIsAboveTheNeck()
        {
            Vector3 middle = new(0f, 1.44f, 0f);
            Assert.IsTrue(HelpTouchRules.IsAtHead(middle, middle));
            // Whoever is patted has walked half a metre on by the time the server hears of it.
            Assert.IsTrue(HelpTouchRules.IsAtHead(middle + new Vector3(0.5f, 0f, 0f), middle));
            Assert.IsFalse(HelpTouchRules.IsAtHead(new Vector3(0.1f, 1.2f, 0f), middle), "a shoulder");
        }

        [Test]
        public void TheHumansHeadIsFound()
        {
            GameObject human = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab"));
            try
            {
                Physics.SyncTransforms();
                Assert.IsTrue(ZoneTargetResolver.TryGetHeadCenter(human.GetComponentInChildren<HumanHealthController>(true), out Vector3 middle));
                Assert.Greater(middle.y, 1.25f);
            }
            finally
            {
                Object.DestroyImmediate(human);
            }
        }

        [Test]
        public void EveryLineHasItsEnglish()
        {
            foreach (HelpTouch touch in new[] { HelpTouch.Hug, HelpTouch.PatHead, HelpTouch.Shake })
            {
                Assert.IsNotNull(ActionMessageKeys.EnglishFor(HelpTouchRules.LineFor(touch)), touch.ToString());
            }
        }

        // Asleep or passed out at a level that has worn below the one that put the body out, or not yet.
        [TestCase("_asleep", nameof(BodyReagents.SedationLevel), 0.7f, false)]
        [TestCase("_asleep", nameof(BodyReagents.SedationLevel), 1.2f, true)]
        [TestCase("_drunkOut", nameof(BodyReagents.Drunk), 80f, false)]
        [TestCase("_drunkOut", nameof(BodyReagents.Drunk), 95f, true)]
        public void AShakeWakesASleeperOnlyOnceTheDoseHasWornDown(string isOut, string level, float value, bool staysOut)
        {
            GameObject body = new("Body");
            try
            {
                BodyReagents reagents = body.AddComponent<BodyReagents>();
                typeof(BodyReagents).GetField(isOut, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(reagents, true);
                typeof(BodyReagents).GetProperty(level).SetValue(reagents, value);
                Assert.IsTrue(reagents.PassedOut, "out until shaken");

                reagents.ServerShakeAwake();

                Assert.AreEqual(staysOut, reagents.PassedOut);
            }
            finally
            {
                Object.DestroyImmediate(body);
            }
        }

        [TestCase(HelpTouch.Hug, false, false, true)]
        [TestCase(HelpTouch.Hug, true, false, false)]
        [TestCase(HelpTouch.PatHead, true, false, false)]
        [TestCase(HelpTouch.Shake, true, false, true)]
        [TestCase(HelpTouch.Hug, false, true, false)]
        [TestCase(HelpTouch.PatHead, false, true, false)]
        [TestCase(HelpTouch.Shake, false, true, false)]
        public void NobodyIsTouchedWhileGettingUp_AndAHelperWhoIsDownOnlyShakes(HelpTouch touch, bool helperIsDown, bool isGettingUp, bool expected)
        {
            Assert.AreEqual(expected, HelpTouchRules.IsPossible(touch, helperIsDown, isGettingUp));
        }
    }
}
