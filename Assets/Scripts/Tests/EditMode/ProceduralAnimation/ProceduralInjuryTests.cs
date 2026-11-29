using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>Phase 4's injured movement: the limp's scale, the hurting overlay's weight, and the captures it plays.</summary>
    public class ProceduralInjuryTests
    {
        private const string ActionsPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanActions.asset";
        private const string PosesPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanKeyPoses.asset";

        [Test]
        public void Limp_StartsAtTheLimpLine_AndIsFullAtADisabledLeg()
        {
            ProceduralBodySettings body = new();

            Assert.That(ProceduralHumanoidAnimator.LimpAmount(LimpSide.None, 1f, body), Is.EqualTo(0f), "No limp side, no limp.");
            Assert.That(ProceduralHumanoidAnimator.LimpAmount(LimpSide.Right, 0.3f, body), Is.EqualTo(0f).Within(1e-5f), "The game's limp line.");
            Assert.That(ProceduralHumanoidAnimator.LimpAmount(LimpSide.Left, 0.65f, body), Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(ProceduralHumanoidAnimator.LimpAmount(LimpSide.Right, 1f, body), Is.EqualTo(1f).Within(1e-5f), "A disabled leg.");
        }

        [TestCase(0f, 0f, 0f)]
        [TestCase(0f, 1f, 0.55f)]
        [TestCase(0f, 0.5f, 0.35f)]
        [TestCase(0.3f, 0.005f, 0f)]
        [TestCase(0.8f, 0.4f, 0.1f)]
        [TestCase(0.7f, 0.9f, 0.51f)]
        public void HurtingOverlay_WeighsAsTheGamesAdditiveLayer(float injuredLeg, float injuredArm, float expected)
        {
            // AnimationOrchestrator.ApplyInjuries: a quarter of the arm past a worse leg of 0.65, else 0.15–0.55 by the arm.
            Assert.That(ProceduralHumanoidAnimator.HurtingOverlayTarget(injuredLeg, injuredArm), Is.EqualTo(expected).Within(1e-4f));
        }

        [Test]
        public void HumanActions_HoldTheInjuredWave_AndTheHurtingOverlay()
        {
            HumanoidActionLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidActionLibrary>(ActionsPath);
            Assert.IsNotNull(library);

            Assert.IsTrue(library.TryGet(ProceduralHumanoidAnimator.WaveActionName, out HumanoidAction wave),
                "No injured wave captured (viewer: Capture the Injured stance, wave and hurting overlay from the twin).");
            Assert.AreEqual(ActionBodyPart.WholeBody, wave.Part);
            // The controller's wave: in over 0.05 s, out from 85% over 0.1 s.
            Assert.That(wave.BlendInSeconds, Is.EqualTo(0.05f).Within(1e-4f));
            Assert.That(wave.BlendOutStart, Is.EqualTo(0.85f * wave.Length).Within(1e-3f));
            Assert.That(wave.BlendOutSeconds, Is.EqualTo(0.1f).Within(1e-4f));

            Assert.IsTrue(library.TryGet(ProceduralHumanoidAnimator.HurtingOverlayName, out HumanoidAction overlay), "No hurting overlay captured.");
            Assert.AreEqual(ActionBodyPart.Loop, overlay.Part);
            Assert.That(overlay.Keys.Count, Is.GreaterThan(3));
            foreach (string bone in overlay.BoneNames)
            {
                // The Upper Body mask: the spine, chest, shoulders, arms and fingers, not the neck, head, hips or legs.
                Assert.That(bone, Is.Not.EqualTo(HumanoidBoneNames.Neck).And.Not.EqualTo(HumanoidBoneNames.Head)
                    .And.Not.EqualTo(HumanoidBoneNames.Hips).And.Not.EqualTo(HumanoidBoneNames.ThighLeft).And.Not.EqualTo(HumanoidBoneNames.ThighRight),
                    $"The overlay holds {bone}, outside the Upper Body mask.");
            }
        }

        [Test]
        public void HumanKeyPoses_HoldTheInjuredStance_StandingAndMovingEachWay()
        {
            HumanoidKeyPoseLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidKeyPoseLibrary>(PosesPath);
            Assert.IsNotNull(library);
            ProceduralBodySettings body = new();

            Assert.IsTrue(library.TryGet(body.InjuredPose, out HumanoidKeyPose injured), "No Injured stance captured.");
            Assert.IsTrue(library.TryGet(body.InjuredStumblePose, out _), "No stumble idle captured.");
            for (int d = 0; d < HumanoidKeyPoseLibrary.MovingSuffixes.Length; d++)
            {
                Assert.IsTrue(library.TryGetMoving(injured, (MoveDirection)d, false, out _), $"No injured walking pose {(MoveDirection)d}.");
                Assert.IsTrue(library.TryGetMoving(injured, (MoveDirection)d, true, out _), $"No injured running pose {(MoveDirection)d}.");
            }
        }
    }
}
