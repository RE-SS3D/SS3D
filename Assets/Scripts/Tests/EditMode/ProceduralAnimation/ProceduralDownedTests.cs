using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>Phase 4's Downed: the falls' root travel, the crawl clock, the bone blend's root, the floor line and the captures.</summary>
    public class ProceduralDownedTests
    {
        private const string ActionsPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanActions.asset";
        private const float CrawlSpeed = 0.375f;
        private const float TurnRadius = 0.4f;

        private static bool FlatFloor(Vector3 point, out Vector3 groundPoint, out Vector3 groundNormal)
        {
            groundPoint = new Vector3(point.x, 0f, point.z);
            groundNormal = Vector3.up;
            return true;
        }

        [Test]
        public void RootTravel_IsLinearBetweenEvenSamples_AndHoldsPastTheEnds()
        {
            Vector3[] path = { Vector3.zero, new(0f, 0f, 1f), new(0.5f, 0f, 3f) };

            Assert.That(HumanoidAction.RootTravelAt(path, 2f, -1f), Is.EqualTo(Vector3.zero));
            Assert.That(HumanoidAction.RootTravelAt(path, 2f, 0.5f).z, Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(HumanoidAction.RootTravelAt(path, 2f, 1.5f).z, Is.EqualTo(2f).Within(1e-5f));
            Assert.That(HumanoidAction.RootTravelAt(path, 2f, 1.5f).x, Is.EqualTo(0.25f).Within(1e-5f));
            Assert.That(HumanoidAction.RootTravelAt(path, 2f, 9f), Is.EqualTo(path[2]), "Past the end the whole travel holds.");
            Assert.That(HumanoidAction.RootTravelAt(System.Array.Empty<Vector3>(), 2f, 1f), Is.EqualTo(Vector3.zero), "No path, no travel.");
        }

        [Test]
        public void RootTravel_HandedOutFrameByFrame_AddsUpToTheWholeTravel()
        {
            Vector3[] path = new Vector3[61];
            for (int i = 0; i < path.Length; i++)
            {
                float t = i / 60f;
                path[i] = new Vector3(0.1f * t, 0f, 2f * t * t);
            }

            Vector3 total = Vector3.zero;
            float clock = 0f;
            for (int frame = 0; frame < 100; frame++)
            {
                float before = clock;
                clock = Mathf.Min(clock + 0.017f, 1f);
                total += HumanoidAction.RootTravelAt(path, 1f, clock) - HumanoidAction.RootTravelAt(path, 1f, before);
            }

            Assert.That(Vector3.Distance(total, path[path.Length - 1]), Is.LessThan(1e-4f));
        }

        [Test]
        public void CrawlClock_RunsASecondPerSecondAtFullSpeed_AndByDistanceBelowIt()
        {
            float cycle = 3.06f;
            Assert.That(ProceduralHumanoidAnimator.AdvanceCrawlClock(0f, CrawlSpeed * 0.5f, 0f, CrawlSpeed, TurnRadius, cycle), Is.EqualTo(0.5f).Within(1e-5f),
                "Half a second at full speed.");
            Assert.That(ProceduralHumanoidAnimator.AdvanceCrawlClock(0f, CrawlSpeed * 0.25f, 0f, CrawlSpeed, TurnRadius, cycle), Is.EqualTo(0.25f).Within(1e-5f),
                "Slower crawling covers less of the cycle for the same time, as far as it travels.");
            Assert.That(ProceduralHumanoidAnimator.AdvanceCrawlClock(3f, CrawlSpeed * 0.1f, 0f, CrawlSpeed, TurnRadius, cycle), Is.EqualTo(0.04f).Within(1e-4f),
                "The clock wraps round the cycle.");
            float turn = ProceduralHumanoidAnimator.AdvanceCrawlClock(0f, 0f, 90f, CrawlSpeed, TurnRadius, cycle);
            Assert.That(turn, Is.EqualTo(Mathf.PI * 0.5f * TurnRadius / CrawlSpeed).Within(1e-4f), "Turning in place crawls the arc.");
            Assert.That(ProceduralHumanoidAnimator.AdvanceCrawlClock(1f, 0f, 0f, CrawlSpeed, TurnRadius, cycle), Is.EqualTo(1f), "Still, the clock waits.");
        }

        [Test]
        public void CrawlWeight_IsFullAtCrawlSpeed_AndShowsTurning()
        {
            Assert.That(ProceduralHumanoidAnimator.CrawlWeightFor(0f, 0f, CrawlSpeed, TurnRadius), Is.EqualTo(0f));
            Assert.That(ProceduralHumanoidAnimator.CrawlWeightFor(CrawlSpeed * 0.5f, 0f, CrawlSpeed, TurnRadius), Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(ProceduralHumanoidAnimator.CrawlWeightFor(CrawlSpeed * 2f, 0f, CrawlSpeed, TurnRadius), Is.EqualTo(1f));
            Assert.That(ProceduralHumanoidAnimator.CrawlWeightFor(0f, 60f, CrawlSpeed, TurnRadius), Is.GreaterThan(0.9f), "Turning 60 degrees a second.");
        }

        [Test]
        public void AlignRootToFrame_LandsTheFramesHipsOnTheBodys_AndTurnsItsHeadTheBodysWay()
        {
            // The body lies with its hips at (2, 0.1, 5) and its head (the hips' up) toward +x; the frame lies along its root's +z with
            // its hips 0.68 m behind the root, as the face-up lying frame does.
            Vector3 hips = new(2f, 0.1f, 5f);
            Vector3 frameHips = new(0f, 0.1f, -0.68f);
            Quaternion frameHipsRotation = Quaternion.FromToRotation(Vector3.up, Vector3.forward);

            ProceduralHumanoidAnimator.AlignRootToFrame(Vector3.zero, Quaternion.identity, hips, Vector3.right, frameHips, frameHipsRotation, true,
                out Vector3 root, out Quaternion rotation);

            Vector3 landed = root + (rotation * frameHips);
            Assert.That(new Vector2(landed.x - hips.x, landed.z - hips.z).magnitude, Is.LessThan(1e-4f), "The frame's hips land on the body's.");
            Assert.That(root.y, Is.EqualTo(0f), "Across the floor only.");
            Vector3 head = rotation * (frameHipsRotation * Vector3.up);
            Assert.That(Vector3.Angle(head, Vector3.right), Is.LessThan(0.01f), "The frame's head points where the body's does.");

            ProceduralHumanoidAnimator.AlignRootToFrame(Vector3.zero, Quaternion.identity, hips, Vector3.right, frameHips, frameHipsRotation, false,
                out _, out Quaternion unturned);
            Assert.That(Quaternion.Angle(unturned, Quaternion.identity), Is.LessThan(0.01f), "A get-up's blend moves the root without turning it.");
        }

        [Test]
        public void FloorLine_FollowsARamp_AndReadsAStepAsTheStairsSlope()
        {
            Vector3 along = Vector3.forward;
            float ramp = Mathf.Tan(8.5f * Mathf.Deg2Rad);
            ProceduralHumanoidAnimator.FitFloorLine(new Vector3(0f, 0f, 0f), new Vector3(0f, ramp * 0.8f, 0.8f), new Vector3(0f, ramp * 1.4f, 1.4f), along,
                out float slope, out float atHips);
            Assert.That(slope, Is.EqualTo(ramp).Within(1e-4f));
            Assert.That(atHips, Is.EqualTo(ramp * 0.8f).Within(1e-4f));

            // Feet and hips on one step, the neck on the next one up (0.15 m): far gentler than the step edge's own 0.15 m over 0.6 m.
            ProceduralHumanoidAnimator.FitFloorLine(new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 0.8f), new Vector3(0f, 0.15f, 1.4f), along,
                out float stepSlope, out _);
            Assert.That(stepSlope, Is.LessThan(0.15f / 0.6f));
            Assert.That(stepSlope, Is.GreaterThan(0f));
        }

        [Test]
        public void GaitPlantAt_PlantsEachFootWhereTheGetUpLeftIt_StandingStill()
        {
            GaitGenerator gait = new(new GaitSettings(), 0.15f);
            gait.Reset(Vector3.zero, 0f, FlatFloor);

            gait.PlantAt(new Vector3(-0.3f, 0.2f, 0.4f), 20f, new Vector3(0.25f, 0.1f, -0.2f), -10f, 0f, FlatFloor);

            Assert.That(gait.Left.PlantPoint, Is.EqualTo(new Vector3(-0.3f, 0f, 0.4f)), "On the floor under it.");
            Assert.That(gait.Right.PlantPoint, Is.EqualTo(new Vector3(0.25f, 0f, -0.2f)));
            Assert.That(gait.Left.PlantYaw, Is.EqualTo(20f));
            Assert.IsFalse(gait.Left.IsSwinging || gait.Right.IsSwinging);
            Assert.IsFalse(gait.IsMoving);
        }

        [Test]
        public void HumanActions_HoldTheFalls_WithTheirTravel()
        {
            HumanoidActionLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidActionLibrary>(ActionsPath);
            Assert.IsNotNull(library);
            // The clips' root motion (the controller's average speeds over their lengths): a step back, about 2 m, about 3.3 m.
            (DownedAnimation.Clip Clip, float Min, float Max)[] falls =
            {
                (DownedAnimation.FallStanding, 0.2f, 0.45f),
                (DownedAnimation.FallWalking, 1.8f, 2.4f),
                (DownedAnimation.FallRunning, 3f, 3.6f),
            };
            foreach ((DownedAnimation.Clip clip, float min, float max) in falls)
            {
                Assert.IsTrue(library.TryGet(clip.StateName, out HumanoidAction fall),
                    $"No {clip.StateName} (viewer: Capture the falls, lying, crawl and get-ups from the twin).");
                Assert.AreEqual(ActionBodyPart.WholeBody, fall.Part);
                Assert.That(fall.BlendInSeconds, Is.EqualTo(0.15f).Within(1e-4f), "Ragdoll's cross-fade into the fall.");
                Assert.IsTrue(fall.HasRootPath, $"{clip.StateName} has no travel.");
                float travel = fall.RootTravelAt(fall.Length).magnitude;
                Assert.That(travel, Is.InRange(min, max), $"{clip.StateName} travels {travel:F2} m.");
            }
        }

        [Test]
        public void HumanActions_HoldTheLyingLoops_AndTheGetUps_AsTheControllerPlaysThem()
        {
            HumanoidActionLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidActionLibrary>(ActionsPath);
            Assert.IsNotNull(library);
            foreach (string loop in new[]
                     {
                         ProceduralHumanoidAnimator.DownedStillActionName, ProceduralHumanoidAnimator.DownedCrawlActionName,
                         ProceduralHumanoidAnimator.DownedFaceUpActionName,
                     })
            {
                Assert.IsTrue(library.TryGet(loop, out HumanoidAction action), $"No {loop}.");
                Assert.AreEqual(ActionBodyPart.Loop, action.Part);
            }

            // The Crawl tree's crawl: Zombie Crawl (5.13 s) at the time scale that makes it 0.375 m/s (1.68).
            library.TryGet(ProceduralHumanoidAnimator.DownedCrawlActionName, out HumanoidAction crawl);
            Assert.That(crawl.Length, Is.EqualTo(3.06f).Within(0.05f));

            foreach (GetUpAnimation.Clip clip in GetUpAnimation.All)
            {
                Assert.IsTrue(library.TryGet(clip.StateName, out HumanoidAction getUp), $"No {clip.StateName}.");
                Assert.AreEqual(ActionBodyPart.WholeBody, getUp.Part);
                Assert.That(getUp.Length, Is.EqualTo(clip.DurationSeconds).Within(1e-3f), "Captured at the controller's 2.5x.");
                Assert.That(getUp.BlendOutStart, Is.EqualTo(GetUpAnimation.BlendOutStart * clip.DurationSeconds).Within(1e-3f), "Control back at 80%.");
                Assert.That(getUp.BlendOutSeconds, Is.EqualTo(clip.BlendOutSeconds).Within(1e-3f), "The stance takes over across the rest.");
            }
        }
    }
}
