using System;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests
{
    /// <summary>
    /// The procedural punch and swings (the owner, 2026-12-08): each punch a little different, a swing moving only its arm,
    /// and a punch's fist put on what it strikes, the floor included.
    /// </summary>
    public class ProceduralPunchTests
    {
        private const string HumanPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";

        /// <summary>Punches a look rule is checked on: each varies (<see cref="PunchVariation"/>), and differently every run.</summary>
        private const int Punches = 30;

        private static readonly float FistWindup = MeleeWeaponProfile.Fists.WindupSeconds;

        /// <summary>When the probe's punch starts, after its warm-up.</summary>
        private const float PunchAt = 0.5f;

        /// <summary>The hand's reach from a standing body's shoulder (<c>Hand</c>).</summary>
        private static readonly SwingReach Reach = new(new Vector3(0.2f, 1.4f, 0f), new RangeLimit(1.5f, 2f));

        private GameObject _human;

        [TearDown]
        public void TearDown()
        {
            if (_human != null)
            {
                Object.DestroyImmediate(_human);
            }
        }

        [Test]
        public void PunchVariation_IsTheSameForTheSamePunch_AndStaysWithinItsBounds()
        {
            float leastEase = float.PositiveInfinity;
            float mostEase = 0f;
            for (int seed = -100; seed < 100; seed++)
            {
                PunchVariation punch = PunchVariation.For(seed, 1f);
                PunchVariation again = PunchVariation.For(seed, 1f);
                Assert.AreEqual(punch.WindupEase, again.WindupEase, "The same punch eased differently.");
                Assert.AreEqual(punch.FistRoll, again.FistRoll, "The same punch rolled differently.");
                Assert.That(punch.WindupEase, Is.InRange(1f / PunchVariation.MaxWindupEase, PunchVariation.MaxWindupEase));
                Assert.That(punch.FollowThroughScale,
                    Is.InRange(1f - PunchVariation.FollowThroughSpread, 1f + PunchVariation.FollowThroughSpread));
                Assert.That(Mathf.Abs(punch.ElbowFlare), Is.LessThanOrEqualTo(PunchVariation.MaxElbowFlare));
                Assert.That(Mathf.Abs(punch.FistRoll), Is.LessThanOrEqualTo(PunchVariation.MaxFistRoll));
                leastEase = Mathf.Min(leastEase, punch.WindupEase);
                mostEase = Mathf.Max(mostEase, punch.WindupEase);
            }

            Assert.Less(leastEase, 0.93f, "No punch drew back early and drove out slower.");
            Assert.Greater(mostEase, 1.07f, "No punch hung back and snapped out late.");

            PunchVariation none = PunchVariation.For(7, 0f);
            Assert.AreEqual(1f, none.WindupEase, 1e-6f);
            Assert.AreEqual(1f, none.FollowThroughScale, 1e-6f);
            Assert.AreEqual(0f, none.ElbowFlare, 1e-6f);
            Assert.AreEqual(0f, none.FistRoll, 1e-6f);
        }

        [TestCase(0.7f)]
        [TestCase(1.5f)]
        public void PunchVariation_EasesOnlyTheWindup_AndLandsOnTheStrike(float ease)
        {
            PunchVariation punch = new(ease, 1f, 0f, 0f);
            const float strike = 0.25f;
            Assert.AreEqual(0f, punch.Warp(0f, strike), 1e-6f);
            Assert.AreEqual(strike, punch.Warp(strike, strike), 1e-6f, "The strike moved off the server's hit.");
            Assert.AreEqual(0.4f, punch.Warp(0.4f, strike), 1e-6f, "The follow-through was eased.");
            float last = 0f;
            for (int i = 1; i <= 20; i++)
            {
                float warped = punch.Warp(strike * i / 20f, strike);
                Assert.Greater(warped, last, "The windup ran backwards.");
                last = warped;
            }

            float half = punch.Warp(strike * 0.5f, strike);
            if (ease > 1f)
            {
                Assert.Less(half, strike * 0.5f, "An ease above 1 did not hang back.");
            }
            else
            {
                Assert.Greater(half, strike * 0.5f, "An ease below 1 did not draw back early.");
            }
        }

        [Test]
        public void SwingChannels_HoldOnlyTheSwingingArm()
        {
            _human = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(HumanPath));
            Assert.IsTrue(ProceduralRig.TryCreate(_human.transform, out ProceduralRig rig, out string error), error);
            Transform[] upper = rig.UpperBodyBones();
            int[] channels = new int[upper.Length];
            for (int b = 0; b < channels.Length; b++)
            {
                channels[b] = b;
            }

            int[] arm = PreparedActions.ArmOnly(upper, channels, rig.ShoulderRight);
            for (int b = 0; b < upper.Length; b++)
            {
                bool held = upper[b].IsChildOf(rig.ShoulderRight);
                Assert.AreEqual(held ? b : -1, arm[b], $"{upper[b].name} is {(held ? "" : "not ")}the swinging arm's.");
            }

            Assert.AreNotEqual(-1, arm[Array.IndexOf(upper, rig.ArmRight.End)], "The swinging hand is not held.");
            Assert.AreEqual(-1, arm[Array.IndexOf(upper, rig.Spine)], "The swing holds the spine.");
            Assert.AreEqual(-1, arm[Array.IndexOf(upper, rig.ArmLeft.Upper)], "The swing holds the other arm.");
        }

        [Test]
        public void SwingTarget_StrikesTheFloorWithinReach_AndNothingFurther()
        {
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            GameObject body = new("Swinger");
            try
            {
                floor.transform.SetPositionAndRotation(new Vector3(0f, -0.5f, 0f), Quaternion.identity);
                floor.transform.localScale = new Vector3(20f, 1f, 20f);
                GameObject own = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                own.transform.SetParent(body.transform, false);
                own.transform.localPosition = Vector3.up;
                Physics.SyncTransforms();
                Vector3 head = new(0f, 1.6f, 0f);

                Assert.IsTrue(SwingTarget.TryFind(body.transform, head, new Vector3(0f, 0f, 0.8f), Reach, out Vector3 target, out _));
                Assert.That(Vector3.Distance(target, new Vector3(0f, 0f, 0.8f)), Is.LessThan(0.01f), "The swing missed the floor it aimed at.");
                Assert.IsFalse(SwingTarget.TryFind(body.transform, head, new Vector3(0f, 0f, 2.5f), Reach, out _, out _),
                    "The floor beyond reach was struck.");
                Assert.IsFalse(SwingTarget.TryFind(body.transform, head, head + (Vector3.forward * 10f), Reach, out _, out _),
                    "A swing at nothing struck something.");
            }
            finally
            {
                Object.DestroyImmediate(body);
                Object.DestroyImmediate(floor);
            }
        }

        /// <summary>
        /// The aim ray passes through the swinger's own colliders (a hand out in front of the head) and stops on the first
        /// thing that isn't the swinger: the case the floor test above can't show, its ray starting inside the body's capsule.
        /// </summary>
        [Test]
        public void SwingTarget_LooksPastTheSwingersOwnColliders_NotPastAnotherBody()
        {
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            GameObject body = new("Swinger");
            GameObject other = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            try
            {
                floor.transform.SetPositionAndRotation(new Vector3(0f, -0.5f, 0f), Quaternion.identity);
                floor.transform.localScale = new Vector3(20f, 1f, 20f);
                Vector3 head = new(0f, 1.6f, 0f);
                Vector3 aim = new(0f, 0f, 0.8f);
                Vector3 onTheWay = Vector3.Lerp(head, aim, 0.4f);
                GameObject hand = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                hand.transform.SetParent(body.transform, false);
                hand.transform.SetPositionAndRotation(onTheWay, Quaternion.identity);
                hand.transform.localScale = Vector3.one * 0.2f;
                other.transform.SetPositionAndRotation(onTheWay + (Vector3.right * 5f), Quaternion.identity);
                other.transform.localScale = Vector3.one * 0.2f;
                Physics.SyncTransforms();

                Assert.IsTrue(SwingTarget.TryFind(body.transform, head, aim, Reach, out Vector3 target, out _));
                Assert.That(Vector3.Distance(target, aim), Is.LessThan(0.01f), "The swing stopped on the swinger's own hand.");

                other.transform.position = onTheWay;
                Physics.SyncTransforms();
                Assert.IsTrue(SwingTarget.TryFind(body.transform, head, aim, Reach, out target, out _));
                Assert.That(Vector3.Distance(target, onTheWay), Is.LessThan(0.15f), "The swing went through what stood in front of it.");

                Assert.IsTrue(SwingTarget.TryFind(body.transform, head, aim, Reach, out target, out _, other.transform));
                Assert.That(Vector3.Distance(target, aim), Is.LessThan(0.01f), "The swing stopped on what the swinger rides.");
            }
            finally
            {
                Object.DestroyImmediate(body);
                Object.DestroyImmediate(other);
                Object.DestroyImmediate(floor);
            }
        }

        /// <summary>
        /// Guards: a person's zones are triggers, so a blow at one was taken for a blow at nothing, with no hold and no kick; and the
        /// capsule around them stopped the fist short of the body.
        /// </summary>
        [Test]
        public void SwingTarget_StrikesAPersonOnTheBody()
        {
            GameObject body = new("Swinger");
            _human = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(HumanPath));
            try
            {
                _human.transform.SetPositionAndRotation(new Vector3(0f, 0f, 0.95f), Quaternion.Euler(0f, 180f, 0f));
                Physics.SyncTransforms();
                Vector3 head = new(0f, 1.6f, 0f);
                Vector3 chest = new(0f, 1.25f, 0.95f);

                Assert.IsTrue(SwingTarget.TryFind(body.transform, head, chest, Reach, out Vector3 target, out StruckKind struck));
                Assert.AreEqual(StruckKind.Body, struck);
                Assert.That(Array.Exists(_human.GetComponentsInChildren<Collider>(),
                    zone => zone.isTrigger && Vector3.Distance(zone.ClosestPoint(target), target) < 0.01f), "The blow stopped short of the body.");
            }
            finally
            {
                Object.DestroyImmediate(body);
            }
        }

        /// <summary>Guards: the blow landed on the server and played as a miss, its reach measured from the feet and 0.3 m shorter.</summary>
        [Test]
        public void SwingTarget_StrikesAPersonAtTheEdgeOfTheHandsReach()
        {
            GameObject body = new("Swinger");
            _human = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(HumanPath));
            try
            {
                Vector3 head = new(0f, 1.6f, 0f);
                _human.transform.SetPositionAndRotation(new Vector3(0f, 0f, 1.35f), Quaternion.Euler(0f, 180f, 0f));
                Physics.SyncTransforms();
                Assert.IsTrue(SwingTarget.TryFind(body.transform, head, new Vector3(0f, 1.25f, 1.35f), Reach, out _, out StruckKind struck));
                Assert.AreEqual(StruckKind.Body, struck);

                _human.transform.position = new Vector3(0f, 0f, 2.2f);
                Physics.SyncTransforms();
                Assert.IsFalse(SwingTarget.TryFind(body.transform, head, new Vector3(0f, 1.25f, 2.2f), Reach, out _, out struck));
                Assert.AreEqual(StruckKind.Nothing, struck);
            }
            finally
            {
                Object.DestroyImmediate(body);
            }
        }

        /// <summary>Guards: the cursor on someone beyond a wall made a blow on the wall a blow at them, out of reach: a miss.</summary>
        [TestCase(4f)]
        [TestCase(1.2f)]
        public void SwingTarget_StrikesTheWallInFrontOfWhoTheCursorIsOn(float personAt)
        {
            GameObject body = new("Swinger");
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _human = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(HumanPath));
            try
            {
                wall.transform.position = new Vector3(0f, 1.2f, 0.75f);
                wall.transform.localScale = new Vector3(2f, 2.4f, 0.1f);
                _human.transform.SetPositionAndRotation(new Vector3(0f, 0f, personAt), Quaternion.Euler(0f, 180f, 0f));
                Physics.SyncTransforms();

                Assert.IsTrue(SwingTarget.TryFind(body.transform, new Vector3(0f, 1.6f, 0f), new Vector3(0f, 1.25f, personAt), Reach,
                    out Vector3 target, out StruckKind struck));
                Assert.AreEqual(StruckKind.Solid, struck);
                Assert.That(target.z, Is.EqualTo(0.7f).Within(0.01f), "The blow went through the wall.");
            }
            finally
            {
                Object.DestroyImmediate(body);
                Object.DestroyImmediate(wall);
            }
        }

        [TestCase(0.15f, 0f, 0.55f, TestName = "Punch_PutsTheFistOnTheFloor")]
        [TestCase(0.1f, 1.25f, 0.6f, TestName = "Punch_PutsTheFistOnAChestInFront")]
        public void Punch_PutsTheFistOnWhatItStrikes(float x, float y, float z)
        {
            Vector3 target = new(x, y, z);
            float nearest = float.PositiveInfinity;
            using (ProceduralBodyProbe probe = new())
            {
                probe.Run(new ProceduralBodyProbe.Script
                {
                    Name = "Punch",
                    Seconds = 1.2f,
                    CombatAt = time => Punching(time, true, target),
                    Observe = (time, body) =>
                    {
                        if (time >= PunchAt)
                        {
                            nearest = Mathf.Min(nearest, Vector3.Distance(Knuckle(body.Rig), target));
                        }
                    },
                });
            }

            Assert.That(nearest, Is.LessThan(0.04f), "The fist never reached what it struck.");
        }

        [Test]
        public void PunchTime_CocksTheFistEarly_AndLandsOnTheStrike()
        {
            const float strike = 0.25f;
            Assert.AreEqual(0f, ActionClock.PunchTime(0f, strike, 0.33f), 1e-6f);
            Assert.AreEqual(strike * ActionClock.PunchCocked, ActionClock.PunchTime(strike * 0.33f, strike, 0.33f), 1e-5f, "The fist was not cocked in time.");
            Assert.AreEqual(strike, ActionClock.PunchTime(strike, strike, 0.33f), 1e-6f, "The strike moved off the server's hit.");
            Assert.AreEqual(0.4f, ActionClock.PunchTime(0.4f, strike, 0.33f), 1e-6f, "The follow-through was retimed.");
            Assert.AreEqual(0.1f, ActionClock.PunchTime(0.1f, strike, 0f), 1e-6f, "A swing that is no punch was retimed.");
        }

        /// <summary>The fist draws back, then is seen to go in: it once crossed two thirds of its way in the frame before the strike.</summary>
        [TestCase(0.7f)]
        [TestCase(1.35f)]
        public void Punch_DrawsBack_ThenDrivesInOverSeveralFrames(float away)
        {
            Vector3 target = new(0.1f, 1.3f, away);
            using ProceduralBodyProbe probe = new();
            for (int punch = 1; punch <= Punches; punch++)
            {
                byte sequence = (byte)punch;
                float rest = 0f;
                float back = 0f;
                float largest = 0f;
                float way = 0f;
                Vector3 last = default;
                probe.Run(new ProceduralBodyProbe.Script
                {
                    Name = "PunchDraw",
                    Seconds = PunchAt + FistWindup + 0.05f,
                    CombatAt = time => Punching(time, true, target, sequence),
                    Observe = (time, body) =>
                    {
                        Vector3 fist = Knuckle(body.Rig);
                        if (time < PunchAt - 0.01f)
                        {
                            rest = fist.z;
                        }
                        else
                        {
                            back = Mathf.Max(back, rest - fist.z);
                            largest = Mathf.Max(largest, Vector3.Distance(fist, last));
                            way = Mathf.Max(way, Vector3.Distance(fist, target));
                        }

                        last = fist;
                    },
                });
                Assert.That(back, Is.GreaterThan(0.08f), $"Punch {punch} never drew its fist back.");
                Assert.That(largest / way, Is.LessThan(0.6f), $"Punch {punch} crossed to its target in one frame.");
            }
        }

        /// <summary>
        /// The bow comes in over the windup: it once came whole in the frame before the strike. It leaves as smoothly, though the
        /// take's own torso springs back meanwhile.
        /// </summary>
        [TestCase(0.15f, 0f, 0.55f, TestName = "Punch_BowsToTheFloorOverTheWindup")]
        [TestCase(0.1f, 1.3f, 0.8f, TestName = "Punch_BowsToAChestOutOfReachOverTheWindup")]
        [TestCase(0.1f, 1.3f, 1.35f, TestName = "Punch_BowsToAChestAtTheEdgeOfReachOverTheWindup")]
        public void Punch_BowsOverTheWindup(float x, float y, float z)
        {
            Vector3 target = new(x, y, z);
            using ProceduralBodyProbe probe = new();
            for (int punch = 1; punch <= Punches; punch++)
            {
                byte sequence = (byte)punch;
                float largest = 0f;
                Quaternion last = Quaternion.identity;
                probe.Run(new ProceduralBodyProbe.Script
                {
                    Name = "PunchBow",
                    Seconds = 1.2f,
                    CombatAt = time => Punching(time, true, target, sequence),
                    Observe = (time, body) =>
                    {
                        Quaternion chest = body.Rig.Chest.rotation;
                        largest = time >= PunchAt ? Mathf.Max(largest, Quaternion.Angle(last, chest)) : 0f;
                        last = chest;
                    },
                });
                Assert.That(largest, Is.LessThan(20f), "The torso bowed, or came back up, in one frame.");
            }
        }

        [Test]
        public void Punch_WithNothingToStrike_LeavesTheOtherArmStill()
        {
            Quaternion[] still = PoseAfterTheStrike(false);
            Quaternion[] punching = PoseAfterTheStrike(true);
            // The torso is free: the saved Punch clip leans the spine and chest into it. The other arm is placed against that
            // torso, so it turns a little with the lean (0.6 degrees at the hand).
            string[] names = { "left shoulder", "left upper arm", "left forearm", "left hand", "right upper arm" };
            for (int i = 0; i < names.Length - 1; i++)
            {
                Assert.That(Quaternion.Angle(still[i], punching[i]), Is.LessThan(1f), $"The punch moved the {names[i]}.");
            }

            Assert.That(Quaternion.Angle(still[^1], punching[^1]), Is.GreaterThan(10f), "The punching arm did not punch.");
        }

        private static Quaternion[] PoseAfterTheStrike(bool punch)
        {
            Quaternion[] pose = null;
            using (ProceduralBodyProbe probe = new())
            {
                probe.Run(new ProceduralBodyProbe.Script
                {
                    Name = "PunchAtNothing",
                    // Ends just past the strike, the arm out, the blend in over.
                    Seconds = PunchAt + FistWindup + 0.03f,
                    CombatAt = time => Punching(punch ? time : 0f, false, default),
                    Observe = (_, body) =>
                    {
                        ProceduralRig rig = body.Rig;
                        pose = new[]
                        {
                            rig.ShoulderLeft.localRotation, rig.ArmLeft.Upper.localRotation, rig.ArmLeft.Lower.localRotation,
                            rig.ArmLeft.End.localRotation, rig.ArmRight.Upper.localRotation,
                        };
                    },
                });
            }

            return pose;
        }

        /// <summary>Harm with an empty hand (the Peaceful pose, the torso on the aim), punching from <see cref="PunchAt"/>.</summary>
        private static ProceduralCombatState Punching(float time, bool hasTarget, Vector3 target, byte sequence = 1) => new()
        {
            Mode = HumanoidCombatMode.Peaceful,
            FollowsAim = true,
            HasAimPoint = hasTarget,
            AimPoint = target,
            ArmHold = ArmHoldPose.Default,
            Action = ProceduralAction.Swing,
            ActionSequence = time >= PunchAt ? sequence : (byte)0,
            ActionWindup = FistWindup,
            HasActionTarget = hasTarget,
            ActionTarget = target,
            Contact = hasTarget ? new SwingContact(target, StruckKind.Nothing) : default,
        };

        /// <summary>The knuckle a fist strikes with (StrikePull's).</summary>
        private static Vector3 Knuckle(ProceduralRig rig) => rig.FingersRight[1][0].position;
    }
}
