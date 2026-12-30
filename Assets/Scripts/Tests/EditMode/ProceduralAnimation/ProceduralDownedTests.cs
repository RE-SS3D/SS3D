using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace EditorTests
{
    /// <summary>Phase 4's Downed: the crawl clock, the bone blend's root, the floor line and the captures.</summary>
    public class ProceduralDownedTests
    {
        private const string ActionsPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanActions.asset";
        private const string ControllerPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanCharacterAnimator.controller";
        private const float CrawlSpeed = 0.375f;
        private const float TurnRadius = 0.4f;

        private static bool FlatFloor(Vector3 point, out Vector3 groundPoint, out Vector3 groundNormal)
        {
            groundPoint = new Vector3(point.x, 0f, point.z);
            groundNormal = Vector3.up;
            return true;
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
        public void HumanActions_HoldTheLyingLoops_AsTheControllerPlaysThem()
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

            // The hand-keyed prone crawl (1.33 s) at the pace that makes it 0.375 m/s: its two hands pull the body 0.52 m a cycle.
            library.TryGet(FloorTimeline.DownedCrawlActionName, out HumanoidAction crawl);
            Assert.That(crawl.Length, Is.EqualTo(1.38f).Within(0.02f));
        }

        [Test]
        public void TheAnimatorsLyingState_PlaysTheTakesTheLoopsAreBakedFrom_SoTheRagdollLaysTheRootWhereTheBodyShows()
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            BlendTree tree = controller.layers[DownedAnimation.Layer].stateMachine.states
                .Select(child => child.state).Single(state => state.name == DownedAnimation.CrawlState).motion as BlendTree;
            Assert.IsNotNull(tree);
            string[] clips = tree.children.Select(child => child.motion.name).ToArray();
            Assert.AreEqual(new[] { DownedAnimation.Still.ClipName, DownedAnimation.Crawl.ClipName }, clips);
            Assert.IsTrue(tree.children.All(child => child.motion.isLooping), "A lying clip stops at its end.");
            HumanoidActionLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidActionLibrary>(ActionsPath);
            library.TryGet(FloorTimeline.DownedCrawlActionName, out HumanoidAction crawl);
            Assert.That(tree.children[1].motion.averageDuration / tree.children[1].timeScale, Is.EqualTo(crawl.Length).Within(0.02f),
                "The Animator crawls at another pace than the body shown.");
        }

        [Test]
        public void Crawling_KeepsTheArmsOnTheFloor_AndAPlantedHandWhereItIs()
        {
            // Setting off arms first, under a chest still down, put a hand 6 cm through the floor.
            const float SetsOff = 1f;
            const float Planted = 0.058f;
            float lowest = float.MaxValue;
            float drift = 0f;
            float[] from = { float.NaN, float.NaN };
            float[] to = { float.NaN, float.NaN };
            using ProceduralBodyProbe probe = new();
            probe.Run(new ProceduralBodyProbe.Script
            {
                Seconds = 6f,
                PresentationAt = _ => ProceduralPresentation.Downed,
                Observe = (time, body) =>
                {
                    TwoBoneChain[] arms = { body.Rig.ArmLeft, body.Rig.ArmRight };
                    for (int side = 0; side < 2; side++)
                    {
                        Vector3 hand = arms[side].End.position;
                        lowest = Mathf.Min(lowest, Mathf.Min(hand.y, arms[side].Lower.position.y));
                        if (time < SetsOff + 1f || hand.y > Planted)
                        {
                            from[side] = to[side] = float.NaN;
                            continue;
                        }

                        from[side] = float.IsNaN(from[side]) ? hand.z : Mathf.Min(from[side], hand.z);
                        to[side] = float.IsNaN(to[side]) ? hand.z : Mathf.Max(to[side], hand.z);
                        drift = Mathf.Max(drift, to[side] - from[side]);
                    }
                },
            }, replay: time => (Vector3.forward * (Mathf.Max(0f, time - SetsOff) * CrawlSpeed), 0f, true,
                time > SetsOff ? Vector3.forward * CrawlSpeed : Vector3.zero));

            Assert.That(lowest, Is.GreaterThan(0.04f), "A hand or an elbow went through the floor.");
            Assert.That(drift, Is.InRange(0.001f, 0.04f), "A planted hand slid along the floor.");
        }

        [Test]
        public void AnElbowUnderTheFloor_IsLiftedOntoIt_WhicheverSideItBendsTo([Values(true, false)] bool left, [Values(1f, -1f)] float side)
        {
            const float Clearance = 0.05f;
            const float Under = 0.03f;
            const float ArmHeight = 0.1f;
            bool checkedArm = false;
            using ProceduralBodyProbe probe = new();
            probe.Run(new ProceduralBodyProbe.Script
            {
                Seconds = 1f / 60f,
                Observe = (_, body) =>
                {
                    TwoBoneChain arm = left ? body.Rig.ArmLeft : body.Rig.ArmRight;
                    float floor = body.Rig.Root.position.y;
                    Vector3 shoulder = new(arm.Upper.position.x, floor + ArmHeight, arm.Upper.position.z);
                    Vector3 wrist = shoulder + (Vector3.forward * (arm.Length * 0.8f));
                    arm.Upper.position = shoulder;

                    // Level first, for how far the elbow stands off the arm's line; then dipped until it is under the floor's clearance.
                    arm.Solve(wrist, Vector3.right * side);
                    float bend = Mathf.Abs(arm.Lower.position.x - shoulder.x);
                    float dip = Mathf.Asin((ArmHeight - Clearance + Under) / bend);
                    arm.Solve(wrist, new Vector3(Mathf.Cos(dip) * side, -Mathf.Sin(dip), 0f));
                    Assert.That(arm.Lower.position.y - floor, Is.EqualTo(Clearance - Under).Within(0.001f), "The arm was not set up.");

                    LyingArms.KeepAboveFloor(body.Rig, Clearance, Clearance);
                    Assert.That(arm.Lower.position.y - floor, Is.EqualTo(Clearance).Within(0.001f), "The elbow's height over the floor.");
                    Assert.That((arm.Lower.position.x - shoulder.x) * side, Is.GreaterThan(0f), "The elbow changed sides.");
                    Assert.That(Vector3.Distance(arm.End.position, wrist), Is.LessThan(0.001f), "The wrist moved.");
                    checkedArm = true;
                },
            });

            Assert.IsTrue(checkedArm);
        }

        [Test]
        public void TurningWhereItLies_KeepsTheElbowsClearOfTheFloor([Values(1f, -1f)] float way)
        {
            // Setting off into a turn dips an elbow 7 mm under its clearance for a tenth of a second.
            const float SetsOff = 1f;
            float lowest = float.MaxValue;
            using ProceduralBodyProbe probe = new();
            probe.Run(new ProceduralBodyProbe.Script
            {
                Seconds = 3f,
                PresentationAt = _ => ProceduralPresentation.Downed,
                Observe = (time, body) =>
                {
                    if (time > SetsOff)
                    {
                        lowest = Mathf.Min(lowest, Mathf.Min(body.Rig.ArmLeft.Lower.position.y, body.Rig.ArmRight.Lower.position.y));
                    }
                },
            }, replay: time => (Vector3.zero, Mathf.Max(0f, time - SetsOff) * 90f * way, true, Vector3.zero));

            Assert.That(lowest, Is.GreaterThan(0.049f), "An elbow sank toward the floor.");
        }

        [Test]
        public void AimingAPistolAfterCrawling_ReachesOutAndPointsAtTheAim()
        {
            const float CrawlsFor = 1.6f;
            Vector3 target = new(0.05f, 0.5f, 5f);
            Transform muzzle = null;
            float reach = 0f;
            float error = 180f;
            using ProceduralBodyProbe probe = new();
            probe.Run(new ProceduralBodyProbe.Script
            {
                Seconds = 3.5f,
                PresentationAt = _ => ProceduralPresentation.Downed,
                Configure = body =>
                {
                    muzzle = new GameObject("Muzzle") { hideFlags = HideFlags.DontSave }.transform;
                    Transform hand = body.Rig.ArmRight.End;
                    Vector3 fingers = hand.rotation * body.Rig.HandAxesRight.Finger;
                    muzzle.SetPositionAndRotation(hand.position + (fingers * 0.2f), Quaternion.LookRotation(fingers));
                    muzzle.SetParent(hand, true);
                },
                CombatAt = time => time < 2f ? default : new ProceduralCombatState
                {
                    Mode = HumanoidCombatMode.Ranged,
                    PistolHold = true,
                    ArmHold = ArmHoldPose.Default,
                    Muzzle = muzzle,
                    HasAimPoint = true,
                    AimPoint = target,
                },
                Observe = (_, body) =>
                {
                    TwoBoneChain arm = body.Rig.ArmRight;
                    reach = Vector3.Distance(arm.Upper.position, arm.End.position) / arm.Length;
                    error = Vector3.Angle(muzzle.forward, target - muzzle.position);
                },
            }, replay: time => (Vector3.forward * (Mathf.Min(time, CrawlsFor) * CrawlSpeed), 0f, true,
                time < CrawlsFor ? Vector3.forward * CrawlSpeed : Vector3.zero));

            Assert.That(error, Is.LessThan(2f), "Degrees between the muzzle and the aim point.");
            Assert.That(reach, Is.GreaterThan(0.65f), "The arm did not reach out from under the chest.");
        }
    }
}
