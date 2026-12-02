using System.Linq;
using FishNet.Component.Animating;
using FishNet.Component.Transforming;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The prefab half of body network state Decision 1: a humanoid body replicates its state through one timeline, so
    /// <c>Human.prefab</c> carries no <c>NetworkTransform</c> or <c>NetworkAnimator</c> of its own. The analyzer rule SS3D0006
    /// covers code; it can't see components on a prefab. The allowed counts are today's channels and only fall: Phase 2
    /// removes the root's <c>NetworkTransform</c> (slice S4) and the <c>NetworkAnimator</c> (S5), and each lowers its count
    /// here to 0 in the same commit.
    /// </summary>
    public class BodyChannelPrefabTests
    {
        private const string HumanPrefabPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";

        /// <summary>The root's own, until slice S4 puts the root on the timeline.</summary>
        private const int AllowedNetworkTransforms = 1;

        /// <summary>The root's, until slice S5 derives every Animator parameter on each peer.</summary>
        private const int AllowedNetworkAnimators = 1;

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
    }
}
