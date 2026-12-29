using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The body's weight behind a swing (<see cref="SwingWeight"/>), the arm settling after it (<see cref="ArmSettle"/>) and the arms
    /// running on as the body stops. That none of it snaps is <c>PoseJumpScenarioTests</c>'.
    /// </summary>
    public class SwingFollowThroughTests
    {
        private const float SwingAt = 0.5f;
        private static readonly Vector3 Chest = new(0.1f, 1.25f, 0.6f);

        [Test]
        public void Swing_DrawsBack_ComesIn_AndCarriesPastOnAMiss()
        {
            float[] lands = Drives(true);
            float[] misses = Drives(false);
            Assert.That(lands.Min(), Is.LessThan(-0.05f), "The body never drew back.");
            Assert.That(Array.IndexOf(lands, lands.Min()), Is.LessThan(Array.IndexOf(lands, lands.Max())), "It drew back after the blow.");
            Assert.That(lands.Max(), Is.InRange(0.7f, 1.3f), "A blow that lands did not bring the body in.");
            Assert.That(misses.Max(), Is.GreaterThan(lands.Max() + 0.15f), "A miss did not carry the body past.");
            Assert.That(Mathf.Abs(lands[^1]), Is.LessThan(0.01f), "The body never came back from a blow.");
            Assert.That(Mathf.Abs(misses[^1]), Is.LessThan(0.01f), "The body never came back from a miss.");
        }

        /// <summary>The blow still lands where it was aimed: the settling arm is exact up to its contact.</summary>
        [Test]
        public void Settle_LeavesTheBlowAlone_ThenTrailsTheArm_AndIsGone()
        {
            Vector3[] stiff = Hands(0f);
            Vector3[] loose = Hands(1f);
            int strike = Mathf.RoundToInt((SwingAt + 0.15f) * 60f);
            float before = 0f;
            float after = 0f;
            for (int i = 0; i < stiff.Length; i++)
            {
                float apart = Vector3.Distance(stiff[i], loose[i]);
                before = i <= strike ? Mathf.Max(before, apart) : before;
                after = i > strike ? Mathf.Max(after, apart) : after;
            }

            Assert.That(before, Is.LessThan(0.001f), "The settling moved the blow.");
            Assert.That(after, Is.InRange(0.02f, 0.18f), "The arm came back as stiffly as before, or strayed too far.");
            Assert.That(Vector3.Distance(stiff[^1], loose[^1]), Is.LessThan(0.002f), "The arm never settled.");
        }

        [Test]
        public void Arms_RunOnForward_AsARunStops()
        {
            float stiff = FurthestForwardAfterAStop(0f);
            float loose = FurthestForwardAfterAStop(7f);
            Assert.That(loose - stiff, Is.GreaterThan(0.03f), "The arms stopped with the body.");
        }

        private static float[] Drives(bool lands)
        {
            List<float> drives = new();
            Run(null, lands, body => drives.Add(body.Blows.Drive));
            return drives.ToArray();
        }

        private static Vector3[] Hands(float settle)
        {
            List<Vector3> hands = new();
            Run(body => body.BodySettings.SwingSettle = settle, true, body => hands.Add(body.Rig.ArmRight.End.position));
            return hands.ToArray();
        }

        private static void Run(Action<ProceduralHumanoidAnimator> configure, bool lands, Action<ProceduralHumanoidAnimator> observe)
        {
            using ProceduralBodyProbe probe = new();
            probe.Run(new ProceduralBodyProbe.Script
            {
                Name = "Swing",
                Seconds = 2.5f,
                Configure = configure,
                CombatAt = time => new ProceduralCombatState
                {
                    Mode = HumanoidCombatMode.Peaceful,
                    FollowsAim = true,
                    HasAimPoint = true,
                    AimPoint = Chest,
                    ArmHold = ArmHoldPose.Weapon,
                    Action = ProceduralAction.Swing,
                    ActionSequence = time >= SwingAt ? 1 : 0,
                    ActionWindup = 0.15f,
                    HasActionTarget = lands,
                    ActionTarget = Chest,
                    ActionStruck = lands ? StruckKind.Solid : StruckKind.Nothing,
                },
                Observe = (_, body) => observe(body),
            });
        }

        private static float FurthestForwardAfterAStop(float perSpeed)
        {
            const float StopAt = 1.5f;
            float furthest = float.NegativeInfinity;
            using ProceduralBodyProbe probe = new();
            probe.Run(new ProceduralBodyProbe.Script
            {
                Name = "RunAndStop",
                Seconds = 3f,
                Run = true,
                Input = time => time < StopAt ? Vector2.up : Vector2.zero,
                Configure = body => body.BodySettings.ArmCarryPerSpeed = perSpeed,
                Observe = (time, body) =>
                {
                    if (time > StopAt + 0.15f)
                    {
                        Transform root = body.transform;
                        Vector3 hands = (body.Rig.ArmLeft.End.position + body.Rig.ArmRight.End.position) * 0.5f;
                        furthest = Mathf.Max(furthest, Vector3.Dot(hands - root.position, root.forward));
                    }
                },
            });
            return furthest;
        }
    }
}
