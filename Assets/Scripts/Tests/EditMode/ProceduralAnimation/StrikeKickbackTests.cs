using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The kick back up the arm of a blow that lands (<see cref="StrikeKickback"/>): hardest off a wall, less off a body, none off
    /// the floor or the air, and over soon after. That it never snaps is <c>PoseJumpScenarioTests</c>'.
    /// </summary>
    public class StrikeKickbackTests
    {
        private const float SwingAt = 0.5f;
        private static readonly Vector3 Chest = new(0.1f, 1.25f, 0.6f);

        /// <summary>The hand's reach from a standing body's shoulder (<c>Hand</c>).</summary>
        private static readonly SwingReach Reach = new(new Vector3(0.2f, 1.4f, 0f), new RangeLimit(1.5f, 2f));

        [TestCase(ArmHoldPose.Default)]
        [TestCase(ArmHoldPose.Weapon)]
        public void Blow_KicksHardestOffAWall_LessOffABody_AndNotOffTheFloor(ArmHoldPose hold)
        {
            float wall = PeakKick(hold, StruckKind.Solid);
            float body = PeakKick(hold, StruckKind.Body);
            float item = PeakKick(hold, StruckKind.Item);
            // The spring is sized to peak at 1; frames fall a little to either side of it.
            Assert.That(wall, Is.EqualTo(1f).Within(0.05f), "A plain blow on a wall does not kick as the settings say.");
            Assert.That(body, Is.LessThan(wall * 0.7f).And.GreaterThan(0.1f), "A body did not take most of the blow.");
            Assert.That(item, Is.LessThan(body).And.GreaterThan(0.1f), "A loose item kicked as a body does.");
            Assert.That(PeakKick(hold, StruckKind.Nothing), Is.Zero, "A swing that struck nothing kicked.");
        }

        [Test]
        public void Blow_KicksByTheWeaponsHeft_AndNotAtAllWhenTurnedOff()
        {
            float fist = StrikeKickback.HeftOf(MeleeWeaponProfile.Fists);
            float knife = StrikeKickback.HeftOf(MeleeWeaponProfile.KitchenKnife);
            float crowbar = StrikeKickback.HeftOf(MeleeWeaponProfile.Crowbar);
            Assert.That(fist, Is.LessThan(knife));
            Assert.That(knife, Is.LessThan(crowbar * 0.7f), "A knife and a crowbar kick alike.");
            Assert.That(PeakKick(ArmHoldPose.Weapon, StruckKind.Solid, crowbar), Is.EqualTo(crowbar).Within(0.08f));
            Assert.That(PeakKick(ArmHoldPose.Weapon, StruckKind.Solid, crowbar, 0f), Is.Zero);
        }

        [Test]
        public void Punch_KicksAtLeastItsOwnHeft_AndAWeaponKeepsItsOwn()
        {
            float fist = StrikeKickback.HeftOf(MeleeWeaponProfile.Fists);
            Assert.That(PeakKick(ArmHoldPose.Default, StruckKind.Solid, fist, 1f, 1.3f), Is.EqualTo(1.3f).Within(0.07f));
            Assert.That(PeakKick(ArmHoldPose.Weapon, StruckKind.Solid, fist, 1f, 1.3f), Is.EqualTo(fist).Within(0.05f));
        }

        /// <summary>The bones, not only the spring: the hand comes away from the wall and the torso rocks back, then all of it settles.</summary>
        [TestCase(false)]
        [TestCase(true)]
        public void Blow_ThrowsTheHandAndTorsoBack_ThenSettles(bool leftHanded)
        {
            Pose[] plain = Record(leftHanded, 0f);
            Pose[] kicked = Record(leftHanded, 1f);
            float handBack = 0f;
            float torsoBack = 0f;
            for (int i = 0; i < plain.Length; i++)
            {
                handBack = Mathf.Max(handBack, plain[i].Hand.z - kicked[i].Hand.z);
                torsoBack = Mathf.Max(torsoBack, Quaternion.Angle(plain[i].Torso, kicked[i].Torso));
            }

            Assert.That(handBack, Is.GreaterThan(0.06f), "The hand was not thrown back.");
            Assert.That(torsoBack, Is.InRange(6f, 25f), "The torso did not rock back, or was thrown too far.");
            Assert.That(Vector3.Distance(plain[^1].Hand, kicked[^1].Hand), Is.LessThan(0.01f), "The arm never settled.");
            Assert.That(Quaternion.Angle(plain[^1].Torso, kicked[^1].Torso), Is.LessThan(0.5f), "The torso never settled.");
        }

        /// <summary>The body swings back and forth after the blow, each time less, and is still again before long.</summary>
        [Test]
        public void Blow_JigglesTheBody_ThenItIsStill()
        {
            System.Collections.Generic.List<float> kick = new();
            using ProceduralBodyProbe probe = new();
            probe.Run(new ProceduralBodyProbe.Script
            {
                Name = "Kickback",
                Seconds = 3f,
                CombatAt = time => Swinging(time, ArmHoldPose.Weapon, StruckKind.Solid, 1f, false),
                Observe = (_, body) => kick.Add(body.Blows.Kick),
            });

            System.Collections.Generic.List<float> swings = new();
            for (int i = 1; i < kick.Count - 1; i++)
            {
                if (kick[i] > kick[i - 1] && kick[i] >= kick[i + 1])
                {
                    swings.Add(kick[i]);
                }
            }

            Assert.That(swings.Count, Is.GreaterThanOrEqualTo(3), "The body was thrown back once and stopped.");
            Assert.That(swings[1], Is.InRange(0.3f, 0.65f), "The swing back does not show, or barely dies down.");
            Assert.That(swings[2], Is.InRange(0.1f, 0.4f), "The third swing does not show, or barely dies down.");
            Assert.That(kick[^1], Is.LessThan(0.01f), "The body never came to rest.");
        }

        [Test]
        public void SwingTarget_TellsAWallFromTheFloor()
        {
            GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            GameObject body = new("Swinger");
            try
            {
                Vector3 head = new(0f, 1.6f, 0f);
                block.transform.position = new Vector3(0f, 1.2f, 1.2f);
                Physics.SyncTransforms();
                Assert.IsTrue(SwingTarget.TryFind(body.transform, head, new Vector3(0f, 1.3f, 0.7f), Reach, out _, out StruckKind wall));
                Assert.AreEqual(StruckKind.Solid, wall);

                block.transform.position = new Vector3(0f, -0.5f, 0.8f);
                Physics.SyncTransforms();
                Assert.IsTrue(SwingTarget.TryFind(body.transform, head, new Vector3(0f, 0f, 0.8f), Reach, out _, out StruckKind floor));
                Assert.AreEqual(StruckKind.Nothing, floor);
            }
            finally
            {
                Object.DestroyImmediate(body);
                Object.DestroyImmediate(block);
            }
        }

        private static float PeakKick(ArmHoldPose hold, StruckKind struck, float heft = 1f, float kickback = 1f, float punchHeft = 0f)
        {
            float peak = 0f;
            using ProceduralBodyProbe probe = new();
            probe.Run(new ProceduralBodyProbe.Script
            {
                Name = "Kickback",
                Seconds = 1.5f,
                Configure = body =>
                {
                    body.BodySettings.StrikeKickback = kickback;
                    body.BodySettings.StrikePunchHeft = punchHeft;
                },
                CombatAt = time => Swinging(time, hold, struck, heft, false),
                Observe = (_, body) => peak = Mathf.Max(peak, body.Blows.Kick),
            });
            return peak;
        }

        private static Pose[] Record(bool leftHanded, float kickback)
        {
            System.Collections.Generic.List<Pose> poses = new();
            using ProceduralBodyProbe probe = new();
            probe.Run(new ProceduralBodyProbe.Script
            {
                Name = "Kickback",
                Seconds = 3f,
                Configure = body => body.BodySettings.StrikeKickback = kickback,
                CombatAt = time => Swinging(time, ArmHoldPose.Weapon, StruckKind.Solid, 1f, leftHanded),
                Observe = (_, body) => poses.Add(new Pose
                {
                    Hand = (leftHanded ? body.Rig.ArmLeft : body.Rig.ArmRight).End.position,
                    Torso = body.Rig.Chest.rotation,
                }),
            });
            return poses.ToArray();
        }

        private static ProceduralCombatState Swinging(float time, ArmHoldPose hold, StruckKind struck, float heft, bool leftHanded) => new()
        {
            Mode = HumanoidCombatMode.Peaceful,
            FollowsAim = true,
            HasAimPoint = true,
            AimPoint = Chest,
            ArmHold = hold,
            WeaponInLeftHand = leftHanded,
            Action = ProceduralAction.Swing,
            ActionSequence = time >= SwingAt ? 1 : 0,
            ActionWindup = 0.15f,
            HasActionTarget = true,
            ActionTarget = Chest,
            Contact = new SwingContact(Chest, struck),
            StrikeHeft = heft,
        };

        private struct Pose
        {
            public Vector3 Hand;
            public Quaternion Torso;
        }
    }
}
