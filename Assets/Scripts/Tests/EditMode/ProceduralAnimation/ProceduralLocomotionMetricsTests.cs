using System.Linq;
using System.Text;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using UnityEngine;
using Script = EditorTests.ProceduralBodyProbe.Script;
using Recording = EditorTests.ProceduralBodyProbe.Recording;

namespace EditorTests
{
    // Guards: the drawn legs and turns of the procedural body on flat ground: feet on the floor while walking at low and high
    // frame rates and both ends of the height slider, no snapping legs at lift-off and landing, legs that clear each other, and
    // turns that lead with the head without whipping · Not cheaper because: the rules are about the final bones after every
    // layer, which only the whole animator on the real skeleton produces
    public class ProceduralLocomotionMetricsTests
    {
        private ProceduralBodyProbe _probe;

        [OneTimeSetUp]
        public void SetUp() => _probe = new ProceduralBodyProbe();

        [OneTimeTearDown]
        public void TearDown() => _probe.Dispose();

        /// <summary>ProceduralBodyScenarios' walk, at low and high frame rates and both ends of the height slider.</summary>
        [Test]
        public void Walking_KeepsAFootDown([Values(30, 40, 60)] int framesPerSecond, [Values(0.88f, 1f, 1.12f)] float scale)
        {
            Recording walk = _probe.Run(ProceduralBodyProbe.OutAndBack(), framesPerSecond, scale);
            Assert.That(walk.FootDownShare(), Is.GreaterThanOrEqualTo(0.97f), "A foot is on the floor in nearly every walking frame");
        }

        [Test]
        public void TurningWalks_DragNoTrailingFoot_AndSnapNoLegAtLiftOffOrLanding()
        {
            StringBuilder failures = new();
            foreach (Script script in ProceduralBodyProbe.TurningWalks())
            {
                Recording r = _probe.Run(script);
                if (r.TrailingBallRise() > 0.03f)
                {
                    failures.Append($"{script.Name}: a trailing foot's ball rose {100f * r.TrailingBallRise():F1} cm. ");
                }

                if (r.LiftAndLandingLegStep() > 25f)
                {
                    failures.Append($"{script.Name}: a leg bone turned {r.LiftAndLandingLegStep():F0}° in a frame at a lift-off or landing. ");
                }
            }

            Assert.That(failures.ToString(), Is.Empty);
        }

        [Test]
        public void Turns_LeadWithTheHead_WithoutWhippingOrWringingTheWaist()
        {
            StringBuilder failures = new();
            foreach (Script script in ProceduralBodyProbe.TurningWalks())
            {
                Recording r = _probe.Run(script);
                // The head may turn at HeadTurnRate (650, so it leads into turns), plus a little from the layers over it.
                if (r.PeakHeadYawRate() > 670f)
                {
                    failures.Append($"{script.Name}: the head turned at {r.PeakHeadYawRate():F0}°/s. ");
                }

                if (r.LargestChestPelvisTwist() > 45f)
                {
                    failures.Append($"{script.Name}: the chest twisted {r.LargestChestPelvisTwist():F0}° from the hips. ");
                }
            }

            float lead = _probe.Run(ProceduralBodyProbe.Turns90()).HeadLeadMilliseconds(1.5f);
            if (lead < 60f)
            {
                failures.Append($"90° turns: the head reached 45° only {lead:F0} ms before the hips. ");
            }

            Assert.That(failures.ToString(), Is.Empty);
        }

        [Test]
        public void ZigZags_KeepTheKneesOverTheFeet()
        {
            Assert.That(_probe.Run(ProceduralBodyProbe.ZigZag(0.5f)).KneeOffFootShare(), Is.LessThanOrEqualTo(0.06f));
            Recording tight = _probe.Run(ProceduralBodyProbe.ZigZag(0.3f));
            Assert.That(tight.KneeOffFootShare(), Is.LessThanOrEqualTo(0.05f));
            Assert.That(tight.ShinsCloseShare(), Is.Zero, "The shins never come closer than their capsules");
        }

        [Test]
        public void Strafing_NeverPassesTheShinsThroughEachOther([Values(false, true)] bool run)
        {
            StringBuilder failures = new();
            foreach ((string name, ProceduralCombatState combat) in Stances())
            {
                float close = _probe.Run(ProceduralBodyProbe.Program(ViewerProgram.StrafeBox, 24f, run, combat)).ShinsCloseShare();
                if (close > (run ? 0.02f : 0.01f))
                {
                    failures.Append($"{name}: shins closer than their capsules in {100f * close:F1}% of frames. ");
                }
            }

            Assert.That(failures.ToString(), Is.Empty);
        }

        /// <summary>Planted feet step rather than spin; only a sharp about-turn forces a foot past its stance's limit.</summary>
        [Test]
        public void Turning_NeverSpinsAPlantedFootFarOnTheSpot()
        {
            StringBuilder failures = new();
            foreach (Script script in ProceduralBodyProbe.TurningWalks().Append(ProceduralBodyProbe.Program(ViewerProgram.StartStop, 22.4f)))
            {
                float pivot = _probe.Run(script).LargestStancePivot();
                if (pivot > 60f)
                {
                    failures.Append($"{script.Name}: a planted foot turned {pivot:F0}° on the spot. ");
                }
            }

            Assert.That(failures.ToString(), Is.Empty);
        }

        /// <summary>The feet land where the body will stop, so a released key is not followed by a shuffle.</summary>
        [Test]
        public void ReleasingTheKey_SettlesTheFeetWithinASecond([Values(2f, 2.13f, 2.27f, 2.4f, 2.55f)] float release)
        {
            Recording walk = _probe.Run(new Script { Name = "Stop", Seconds = 4.5f, Input = t => t < release ? Vector2.up : Vector2.zero });
            Assert.That(walk.LastStepAfter(release), Is.LessThanOrEqualTo(0.95f), "The last step lands soon after the key is up");
        }

        /// <summary>
        /// With the owner's input replicated, other players see legs as sound as the owner does. Their steps need not land on
        /// the same spots: the stride clock's phase depends on every earlier step.
        /// </summary>
        [Test]
        public void Observers_SeeTheLegsAsSoundAsTheOwnersDo([Values(0.1f, 0.15f)] float latency)
        {
            StringBuilder failures = new();
            foreach (Script script in ProceduralBodyProbe.TurningWalks())
            {
                Recording seen = _probe.Observe(_probe.Run(script), latency);
                Check(seen.ShinsCloseShare() <= 0.01f, $"shins through each other in {100f * seen.ShinsCloseShare():F1}% of frames");
                Check(seen.KneeOffFootShare() <= 0.09f, $"knees off the feet in {100f * seen.KneeOffFootShare():F0}% of samples");
                Check(seen.TrailingBallRise() <= 0.035f, $"a trailing foot's ball {100f * seen.TrailingBallRise():F1} cm up");
                Check(seen.LargestStancePivot() <= 60f, $"a planted foot turned {seen.LargestStancePivot():F0}° on the spot");

                void Check(bool holds, string problem)
                {
                    if (!holds)
                    {
                        failures.Append($"{script.Name} seen {1000f * latency:F0} ms late: {problem}. ");
                    }
                }
            }

            Assert.That(failures.ToString(), Is.Empty);
        }

        [Test]
        public void Report_TheNumbersOfEveryScript()
        {
            StringBuilder report = new("[ProceduralMetrics] script: foot down % | trailing ball rise cm | lift/land leg step ° | shins close % | pivot ° | knee off % | head/pelvis °/s | twist °\n");
            Script[] scripts =
            {
                ProceduralBodyProbe.OutAndBack(),
                ProceduralBodyProbe.Reversal(false),
                ProceduralBodyProbe.Reversal(true),
                ProceduralBodyProbe.Turns90(),
                ProceduralBodyProbe.ZigZag(0.5f),
                ProceduralBodyProbe.ZigZag(0.3f),
                ProceduralBodyProbe.Spin(),
                ProceduralBodyProbe.Program(ViewerProgram.StartStop, 22.4f),
                ProceduralBodyProbe.Program(ViewerProgram.TurnInPlace, 16f),
                ProceduralBodyProbe.Program(ViewerProgram.Circle, 20f),
            };
            foreach (Script script in scripts)
            {
                Append(report, _probe.Run(script));
            }

            foreach (bool run in new[] { false, true })
            {
                foreach ((string name, ProceduralCombatState combat) in Stances())
                {
                    Recording strafe = _probe.Run(ProceduralBodyProbe.Program(ViewerProgram.StrafeBox, 24f, run, combat));
                    report.Append(name).Append(' ');
                    Append(report, strafe);
                }
            }

            Recording turns = _probe.Run(ProceduralBodyProbe.Turns90());
            report.Append($"head leads the pelvis to 45° by {turns.HeadLeadMilliseconds(1.5f):F0} ms\n");
            Debug.Log(report.ToString());
        }

        private static void Append(StringBuilder report, Recording r) =>
            report.Append($"{r.Script.Name}: {100f * r.FootDownShare():F1} | {100f * r.TrailingBallRise():F1} | {r.LiftAndLandingLegStep():F0} | "
                + $"{100f * r.ShinsCloseShare():F1} | {r.LargestStancePivot():F0} | {100f * r.KneeOffFootShare():F0} | "
                + $"{r.PeakHeadYawRate():F0}/{r.PeakPelvisYawRate():F0} | {r.LargestChestPelvisTwist():F0}\n");

        private static (string, ProceduralCombatState)[] Stances() => new[]
        {
            ("peaceful", default(ProceduralCombatState)),
            ("fists", new ProceduralCombatState { Mode = HumanoidCombatMode.Melee }),
            ("melee", new ProceduralCombatState { Mode = HumanoidCombatMode.Melee, ArmHold = ArmHoldPose.Weapon }),
            ("rifle", new ProceduralCombatState { Mode = HumanoidCombatMode.Ranged }),
            ("pistol", new ProceduralCombatState { Mode = HumanoidCombatMode.Ranged, PistolHold = true }),
        };
    }
}
