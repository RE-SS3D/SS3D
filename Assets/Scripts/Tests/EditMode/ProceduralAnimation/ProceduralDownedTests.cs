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
            Assert.That(FloorTimeline.AdvanceCrawlClock(0f, CrawlSpeed * 0.5f, 0f, CrawlSpeed, TurnRadius, cycle), Is.EqualTo(0.5f).Within(1e-5f),
                "Half a second at full speed.");
            Assert.That(FloorTimeline.AdvanceCrawlClock(0f, CrawlSpeed * 0.25f, 0f, CrawlSpeed, TurnRadius, cycle), Is.EqualTo(0.25f).Within(1e-5f),
                "Slower crawling covers less of the cycle for the same time, as far as it travels.");
            Assert.That(FloorTimeline.AdvanceCrawlClock(3f, CrawlSpeed * 0.1f, 0f, CrawlSpeed, TurnRadius, cycle), Is.EqualTo(0.04f).Within(1e-4f),
                "The clock wraps round the cycle.");
            float turn = FloorTimeline.AdvanceCrawlClock(0f, 0f, 90f, CrawlSpeed, TurnRadius, cycle);
            Assert.That(turn, Is.EqualTo(Mathf.PI * 0.5f * TurnRadius / CrawlSpeed).Within(1e-4f), "Turning in place crawls the arc.");
            Assert.That(FloorTimeline.AdvanceCrawlClock(1f, 0f, 0f, CrawlSpeed, TurnRadius, cycle), Is.EqualTo(1f), "Still, the clock waits.");

            // A lying body turns as fast as a standing one: 720°/s for a 60th of a second would play the loop at 13 times its speed.
            float frame = 1f / 60f;
            float spun = FloorTimeline.AdvanceCrawlClock(0f, CrawlSpeed * frame, 12f, CrawlSpeed, TurnRadius, cycle, 1.5f * frame);
            Assert.That(spun, Is.EqualTo(1.5f * frame).Within(1e-5f), "A fast turn raced through the crawl loop.");
        }

        [Test]
        public void LyingTurn_TheHipsTrailATurn_NoFurtherThanTheMost_AndCatchUpOnceItStops()
        {
            // The owner, 2026-12-08: "would be nice if the spine angled towards the movement insted of rotating the whole body instantly".
            const float FollowSeconds = 0.3f;
            const float MaxLag = 60f;
            const float Dt = 1f / 60f;
            LyingTurn turn = new();
            for (int i = 0; i < 120; i++)
            {
                turn.Advance(100f * Dt, Dt, FollowSeconds, MaxLag);
            }

            Assert.That(turn.Lag, Is.EqualTo(100f * FollowSeconds).Within(1.5f), "A steady turn leaves the hips its rate times the follow time behind.");

            for (int i = 0; i < 60; i++)
            {
                turn.Advance(720f * Dt, Dt, FollowSeconds, MaxLag);
            }

            Assert.That(turn.Lag, Is.InRange(MaxLag * 0.9f, MaxLag), "A fast turn left the hips further behind than the most.");

            for (int i = 0; i < 60; i++)
            {
                turn.Advance(0f, Dt, FollowSeconds, MaxLag);
            }

            Assert.That(turn.Lag, Is.LessThan(MaxLag * 0.05f), "A second after the turn stopped the hips had not caught up.");

            // The lying pose's hips, in root space, turn back about the root by the lag.
            LyingTurn back = new();
            back.Advance(40f, 0f, FollowSeconds, MaxLag);
            Vector3 hips = new(0.27f, 0.12f, 0f);
            Quaternion hipsRotation = Quaternion.identity;
            back.TurnHips(ref hips, ref hipsRotation);
            Assert.That(Vector3.SignedAngle(Vector3.right, new Vector3(hips.x, 0f, hips.z), Vector3.up), Is.EqualTo(-40f).Within(1e-3f));
            Assert.That(hips.y, Is.EqualTo(0.12f).Within(1e-6f));
            Assert.That(Vector3.SignedAngle(Vector3.forward, hipsRotation * Vector3.forward, Vector3.up), Is.EqualTo(-40f).Within(1e-3f));

            back.Advance(30f, Dt, 0f, MaxLag);
            Assert.AreEqual(0f, back.Lag, "With no follow time the whole body turns at once.");
        }

        [Test]
        public void LyingPose_OnceItCrawls_HoldsTheCrawlWhenItStops_TillItLiesDownAgain()
        {
            // The owner, 2026-12-08: "it feels weird to go back to that idle all the time".
            FloorTimeline timeline = new();
            timeline.LieDown();
            timeline.LieFaceDown(0f, 0.1f, 0.05f);
            Assert.AreEqual(0f, timeline.CrawlWeight, "Lying down, before any crawl, the still pose shows.");

            timeline.LieFaceDown(1f, 0.1f, 0.02f);
            Assert.That(timeline.CrawlWeight, Is.EqualTo(0.2f).Within(1e-5f));
            timeline.LieFaceDown(0f, 0.1f, 0.05f);
            Assert.That(timeline.CrawlWeight, Is.EqualTo(0.7f).Within(1e-5f), "A tap that stops still goes all the way into the crawl.");
            for (int i = 0; i < 20; i++)
            {
                timeline.LieFaceDown(0f, 0.1f, 0.05f);
            }

            Assert.AreEqual(1f, timeline.CrawlWeight, "Stopped, the body went back to the still pose.");

            float stoppedAt = timeline.CrawlTime;
            timeline.Crawl(0f, 0f, CrawlSpeed, TurnRadius, 3.06f, 1f);
            Assert.AreEqual(stoppedAt, timeline.CrawlTime, "Stopped, the crawl holds where its clock stopped.");

            timeline.LieDown();
            Assert.AreEqual(0f, timeline.CrawlWeight, "Lying down again starts from the still pose.");
        }

        [Test]
        public void LyingAlignment_PutsTheStillPoseOnTheCrawlsLine_SoStartingToCrawlLeavesTheBodyWhereItLies()
        {
            // The owner, 2026-12-08: "the camera is still snapping on the crawling movement start and end".
            HumanoidActionLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidActionLibrary>(ActionsPath);
            Assert.IsNotNull(library);
            Assert.IsTrue(library.TryGet(FloorTimeline.DownedStillActionName, out HumanoidAction still));
            Assert.IsTrue(library.TryGet(FloorTimeline.DownedCrawlActionName, out HumanoidAction crawl));
            LyingAlignment.Mean(still.Keys, still.Length, out Vector3 stillHips, out float stillYaw);
            LyingAlignment.Mean(crawl.Keys, crawl.Length, out Vector3 crawlHips, out float crawlYaw);
            Assert.That(Mathf.Abs(crawlYaw), Is.LessThan(10f), "The crawl lies along the root's forward.");
            Assert.That(new Vector2(crawlHips.x, crawlHips.z).magnitude, Is.LessThan(0.15f), "The crawl's hips sit on the root.");

            LyingAlignment.Onto(stillHips, stillYaw, crawlHips, crawlYaw, out Quaternion turn, out Vector3 shift);
            Vector3 aligned = (turn * stillHips) + shift;
            Assert.That(new Vector2(aligned.x - crawlHips.x, aligned.z - crawlHips.z).magnitude, Is.LessThan(1e-4f), "The still hips land on the crawl's.");
            Assert.That(aligned.y, Is.EqualTo(stillHips.y).Within(1e-5f), "The still pose keeps its height.");
            Assert.That(Mathf.DeltaAngle(LyingAlignment.LyingYaw(turn * still.Keys[0].HipsRotation), crawlYaw), Is.EqualTo(0f).Within(0.01f),
                "The still pose lies along the crawl's line.");
        }

        [Test]
        public void CrawlStart_GoesInAsAWave_ArmsFirstLegsLast_EasingInAndOut()
        {
            // The owner, 2026-12-08: "the transition is a bit rough, can we make it a bit more procedural?"
            const float Arms = 0f;
            const float Trunk = 0.2f;
            const float Legs = 0.35f;
            foreach (float from in new[] { Arms, Trunk, Legs })
            {
                Assert.AreEqual(0f, CrawlStart.Share(0f, from), "Before the start, the still pose.");
                Assert.AreEqual(1f, CrawlStart.Share(1f, from), "At its end, the crawl.");
            }

            Assert.That(CrawlStart.Share(0.3f, Arms), Is.GreaterThan(CrawlStart.Share(0.3f, Trunk)));
            Assert.That(CrawlStart.Share(0.3f, Trunk), Is.GreaterThan(CrawlStart.Share(0.3f, Legs)), "The legs set off last.");
            Assert.AreEqual(0f, CrawlStart.Share(0.3f, Legs), "The legs wait for the arms.");
            Assert.That(CrawlStart.Share(0.05f, Arms), Is.LessThan(0.05f), "The arms set off slowly, not at full speed.");
            Assert.That(1f - CrawlStart.Share(0.6f, Arms), Is.LessThan(0.05f), "The arms arrive slowly.");
            Assert.AreEqual(CrawlStart.Share(0.5f, Trunk), CrawlStart.TrunkShare(0.5f), "The hips go with the trunk.");
        }

        [Test]
        public void CrawlStart_SetsOffAtTheCrawlsFrameNearestTheStillPose()
        {
            HumanoidActionLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidActionLibrary>(ActionsPath);
            Assert.IsNotNull(library);
            Assert.IsTrue(library.TryGet(FloorTimeline.DownedStillActionName, out HumanoidAction still));
            Assert.IsTrue(library.TryGet(FloorTimeline.DownedCrawlActionName, out HumanoidAction crawl));
            float phase = CrawlStart.NearestPhase(still, crawl);
            Assert.That(phase, Is.InRange(0f, crawl.Length));

            float TurnAt(float time)
            {
                foreach (ActionKey key in crawl.Keys)
                {
                    if (!Mathf.Approximately(key.Time, time))
                    {
                        continue;
                    }

                    float turn = 0f;
                    for (int b = 0; b < crawl.BoneNames.Count; b++)
                    {
                        int s = 0;
                        while (s < still.BoneNames.Count && still.BoneNames[s] != crawl.BoneNames[b])
                        {
                            s++;
                        }

                        if (s < still.BoneNames.Count && !crawl.BoneNames[b].StartsWith("c_"))
                        {
                            turn += Quaternion.Angle(still.Keys[0].Rotations[s], key.Rotations[b]);
                        }
                    }

                    return turn;
                }

                return float.NaN;
            }

            float nearest = TurnAt(phase);
            Assert.That(nearest, Is.LessThan(TurnAt(crawl.Keys[0].Time) * 0.9f), "Setting off at the crawl's first frame is as near as it gets.");
            foreach (ActionKey key in crawl.Keys)
            {
                Assert.That(TurnAt(key.Time), Is.GreaterThanOrEqualTo(nearest - 1e-3f), $"The frame at {key.Time:F2} s is nearer the still pose.");
            }
        }

        [Test]
        public void CrawlWeight_IsFullAtCrawlSpeed_AndShowsTurning()
        {
            Assert.That(FloorTimeline.CrawlWeightFor(0f, 0f, CrawlSpeed, TurnRadius), Is.EqualTo(0f));
            Assert.That(FloorTimeline.CrawlWeightFor(CrawlSpeed * 0.5f, 0f, CrawlSpeed, TurnRadius), Is.EqualTo(0.5f).Within(1e-5f));
            Assert.That(FloorTimeline.CrawlWeightFor(CrawlSpeed * 2f, 0f, CrawlSpeed, TurnRadius), Is.EqualTo(1f));
            Assert.That(FloorTimeline.CrawlWeightFor(0f, 60f, CrawlSpeed, TurnRadius), Is.GreaterThan(0.9f), "Turning 60 degrees a second.");
        }

        [Test]
        public void AlignRootToFrame_LandsTheFramesHipsOnTheBodys_AndTurnsItsHeadTheBodysWay()
        {
            // The body lies with its hips at (2, 0.1, 5) and its head (the hips' up) toward +x; the frame lies along its root's +z with
            // its hips 0.68 m behind the root.
            Vector3 hips = new(2f, 0.1f, 5f);
            Vector3 frameHips = new(0f, 0.1f, -0.68f);
            Quaternion frameHipsRotation = Quaternion.FromToRotation(Vector3.up, Vector3.forward);

            FloorTimeline.AlignRootToFrame(Vector3.zero, Quaternion.identity, hips, Vector3.right, frameHips, frameHipsRotation, true,
                out Vector3 root, out Quaternion rotation);

            Vector3 landed = root + (rotation * frameHips);
            Assert.That(new Vector2(landed.x - hips.x, landed.z - hips.z).magnitude, Is.LessThan(1e-4f), "The frame's hips land on the body's.");
            Assert.That(root.y, Is.EqualTo(0f), "Across the floor only.");
            Vector3 head = rotation * (frameHipsRotation * Vector3.up);
            Assert.That(Vector3.Angle(head, Vector3.right), Is.LessThan(0.01f), "The frame's head points where the body's does.");

            FloorTimeline.AlignRootToFrame(Vector3.zero, Quaternion.identity, hips, Vector3.right, frameHips, frameHipsRotation, false,
                out _, out Quaternion unturned);
            Assert.That(Quaternion.Angle(unturned, Quaternion.identity), Is.LessThan(0.01f), "A get-up's blend moves the root without turning it.");
        }

        [Test]
        public void FloorLine_FollowsARamp_AndReadsAStepAsTheStairsSlope()
        {
            Vector3 along = Vector3.forward;
            float ramp = Mathf.Tan(8.5f * Mathf.Deg2Rad);
            FloorPoser.FitFloorLine(new Vector3(0f, 0f, 0f), new Vector3(0f, ramp * 0.8f, 0.8f), new Vector3(0f, ramp * 1.4f, 1.4f), along,
                out float slope, out float atHips);
            Assert.That(slope, Is.EqualTo(ramp).Within(1e-4f));
            Assert.That(atHips, Is.EqualTo(ramp * 0.8f).Within(1e-4f));

            // Feet and hips on one step, the neck on the next one up (0.15 m): far gentler than the step edge's own 0.15 m over 0.6 m.
            FloorPoser.FitFloorLine(new Vector3(0f, 0f, 0f), new Vector3(0f, 0f, 0.8f), new Vector3(0f, 0.15f, 1.4f), along,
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
                         FloorTimeline.DownedStillActionName, FloorTimeline.DownedCrawlActionName,
                     })
            {
                Assert.IsTrue(library.TryGet(loop, out HumanoidAction action), $"No {loop}.");
                Assert.AreEqual(ActionBodyPart.Loop, action.Part);
            }

            // The Crawl tree's crawl: Zombie Crawl (5.13 s) at the time scale that makes it 0.375 m/s (1.68).
            library.TryGet(FloorTimeline.DownedCrawlActionName, out HumanoidAction crawl);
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
