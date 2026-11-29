using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Eiko's character controller port: the hand-keyed Peaceful clips are humanoid, loop, and keep the body's root
    /// in the pose (left out, the body turned toward the back foot on every step), and a hand-keyed throw lets go of
    /// the arms before its exit blend (whose hold pose raised the hands for a moment).
    /// </summary>
    public class HandKeyedAnimationTests
    {
        [TestCase("HandKeyedIdle")]
        [TestCase("HandKeyedWalk")]
        [TestCase("HandKeyedRun")]
        public void HandKeyedLocomotion_IsHumanoid_AndKeepsItsRootInThePose(string name)
        {
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"Assets/Art/Animations/Hand Keyed/{name}.anim");
            Assert.IsNotNull(clip, name + " exists (SS3D → Animation → Rebuild Combat Stance Blend Trees)");
            Assert.IsTrue(clip.humanMotion, name + " is baked to humanoid");
            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            Assert.IsTrue(settings.loopTime, name + " loops");
            Assert.IsTrue(settings.loopBlendOrientation && settings.keepOriginalOrientation,
                name + " bakes its root rotation into the pose, or the body counter-turns every step");
            Assert.IsTrue(settings.loopBlendPositionY && settings.loopBlendPositionXZ, name + " bakes its root position into the pose");
        }

        [Test]
        public void HandKeyedThrow_LetsGoOfTheArmsBeforeItsExitBlend()
        {
            for (int variant = 0; variant < ThrowAnimation.Variants.Length; variant++)
            {
                ThrowAnimation.Clip clip = ThrowAnimation.Variants[variant];
                if (!clip.HandKeyed)
                {
                    continue;
                }

                Assert.Greater(ThrowAnimation.PlaySeconds(variant), clip.ReleaseSeconds, clip.StateName + " holds the arm until the release");
                Assert.Less(ThrowAnimation.PlaySeconds(variant), clip.LengthSeconds * ThrowAnimation.ExitTime,
                    clip.StateName + " fades its layer before the state blends into the hold pose");
            }
        }
    }
}
