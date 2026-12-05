using System.Linq;
using FishNet.Component.Animating;
using FishNet.Component.Transforming;
using FishNet.Object;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The prefab half of body network state Decision 1: a humanoid body replicates its state through one timeline, so
    /// <c>Human.prefab</c> carries no <c>NetworkTransform</c> or <c>NetworkAnimator</c> of its own. The analyzer rule SS3D0006
    /// covers code; it can't see components on a prefab. The allowed counts are today's channels and only fall: Phase 2
    /// removed the root's <c>NetworkTransform</c> (slice S4) and the <c>NetworkAnimator</c> (S5): every Animator parameter is
    /// written on each peer from the timeline.
    /// </summary>
    public class BodyChannelPrefabTests
    {
        private const string HumanPrefabPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";

        /// <summary>None: slice S4 put the root on the timeline.</summary>
        private const int AllowedNetworkTransforms = 0;

        /// <summary>None: slice S5 derives every Animator parameter on each peer.</summary>
        private const int AllowedNetworkAnimators = 0;

        [Test]
        public void HumanPrefab_HasNoNewBodyChannels()
        {
            GameObject human = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefabPath);
            Assert.IsNotNull(human, HumanPrefabPath);

            string[] transforms = human.GetComponentsInChildren<NetworkTransform>(true).Select(c => c.name).ToArray();
            string[] animators = human.GetComponentsInChildren<NetworkAnimator>(true).Select(c => c.name).ToArray();
            Assert.That(transforms.Length, Is.EqualTo(AllowedNetworkTransforms),
                $"NetworkTransforms on Human.prefab: {string.Join(", ", transforms)}. Body state goes on the body's timeline; "
                + "when one goes, lower AllowedNetworkTransforms to match.");
            Assert.That(animators.Length, Is.EqualTo(AllowedNetworkAnimators),
                $"NetworkAnimators on Human.prefab: {string.Join(", ", animators)}. Body state goes on the body's timeline; "
                + "when one goes, lower AllowedNetworkAnimators to match.");
        }

        /// <summary>
        /// Phase 4, P4.2: the body's walk is predicted (Decision 19), and no client gets another body's input (Decision 20):
        /// state forwarding off. <c>BodyPredictionPrefabSetup</c> sets it.
        /// </summary>
        [Test]
        public void HumanPrefab_PredictsItsWalk_WithoutStateForwarding()
        {
            GameObject human = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefabPath);
            Assert.IsNotNull(human, HumanPrefabPath);

            NetworkObject networkObject = human.GetComponent<NetworkObject>();
            Assert.IsTrue(networkObject.EnablePrediction, "Human.prefab's NetworkObject must predict: run SS3D > Entities > Run All Human Prefab Recipes.");
            Assert.IsFalse(new SerializedObject(networkObject).FindProperty("_enableStateForwarding").boolValue,
                "State forwarding sends every body's input to every client (Decision 20): run the Human prefab recipes.");
        }
    }
}
