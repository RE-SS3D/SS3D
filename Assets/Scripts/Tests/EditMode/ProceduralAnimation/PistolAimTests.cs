using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// Where a pistol held out points once the aim has settled: ahead and at the floor two metres away, on the deck and floating.
    /// Closer than that it misses, which is still to fix (entities-procedural-poses.md, Pitfalls).
    /// </summary>
    public class PistolAimTests
    {
        /// <summary>As ProceduralBodyScenarios allows the game's gun, degrees.</summary>
        private const float MaxMuzzleError = 8f;

        [TestCase(0.1f, 1.3f, 3f, false, TestName = "Ahead")]
        [TestCase(0.1f, 0f, 2f, false, TestName = "AtTheFloorTwoMetresAway")]
        [TestCase(0.1f, 1.3f, 3f, true, TestName = "AheadWhileFloating")]
        [TestCase(0.1f, 0f, 2f, true, TestName = "AtTheFloorTwoMetresAwayWhileFloating")]
        public void Pistol_PointsAtTheAim(float x, float y, float z, bool floats)
        {
            Vector3 target = new(x, y, z);
            using ProceduralBodyProbe probe = new();
            Transform muzzle = null;
            float error = 180f;
            probe.Run(new ProceduralBodyProbe.Script
            {
                Name = "Aim",
                Seconds = 2f,
                FloatsAt = _ => floats,
                Configure = body =>
                {
                    muzzle = new GameObject("Muzzle") { hideFlags = HideFlags.DontSave }.transform;
                    Transform hand = body.Rig.ArmRight.End;
                    Vector3 fingers = hand.rotation * body.Rig.HandAxesRight.Finger;
                    muzzle.SetPositionAndRotation(hand.position + (fingers * 0.2f), Quaternion.LookRotation(fingers));
                    muzzle.SetParent(hand, true);
                },
                CombatAt = _ => new ProceduralCombatState
                {
                    Mode = HumanoidCombatMode.Ranged,
                    PistolHold = true,
                    ArmHold = ArmHoldPose.Default,
                    Muzzle = muzzle,
                    HasAimPoint = true,
                    AimPoint = target,
                },
                Observe = (_, _) => error = Vector3.Angle(muzzle.forward, target - muzzle.position),
            });
            TestContext.WriteLine($"{error:F1} degrees off");
            Assert.That(error, Is.LessThan(MaxMuzzleError), "Degrees between the muzzle and the aim point");
        }
    }
}
