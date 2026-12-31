using NUnit.Framework;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Restraints;
using UnityEngine;

namespace EditorTests
{
    /// <summary>The grab's rules (main-hud.md §7): what a click tightens, how long it all takes, and the byte the grip travels as.</summary>
    public class GrabRulesTests
    {
        [TestCase(GrabStage.Drag, false, true, GrabStage.Hold)]
        [TestCase(GrabStage.Drag, true, true, GrabStage.Hold)]
        [TestCase(GrabStage.Hold, false, false, GrabStage.Hold)]
        [TestCase(GrabStage.Hold, true, true, GrabStage.Choke)]
        [TestCase(GrabStage.Choke, false, false, GrabStage.Choke)]
        [TestCase(GrabStage.Choke, true, false, GrabStage.Choke)]
        public void AClickOnThemTightensOneStage_AndOnlyHarmChokes(GrabStage stage, bool harm, bool tightens, GrabStage expected)
        {
            Assert.AreEqual(tightens, GrabRules.TryTighten(stage, harm, out GrabStage next));
            Assert.AreEqual(expected, next);
        }

        [Test]
        public void TheGripSurvivesItsByte()
        {
            foreach (HandSide hand in new[] { HandSide.Left, HandSide.Right })
            {
                foreach (GrabStage stage in new[] { GrabStage.Drag, GrabStage.Hold, GrabStage.Choke })
                {
                    foreach (bool struggling in new[] { false, true })
                    {
                        GrabGrip back = GrabGrip.Unpack(new GrabGrip(hand, stage, struggling).Packed);
                        Assert.AreEqual((hand, stage, struggling), (back.Hand, back.Stage, back.Struggling));
                    }
                }
            }
        }

        [Test]
        public void APlainDragsByteIsItsHand()
        {
            Assert.AreEqual((byte)HandSide.Left, new GrabGrip(HandSide.Left).Packed);
            Assert.AreEqual((byte)HandSide.Right, new GrabGrip(HandSide.Right).Packed);
        }

        [Test]
        public void AStruggleGoesOnAgainstATighterOrLooserGrip_AndEndsWithTheHold()
        {
            GrabGrip hold = new(HandSide.Left, GrabStage.Hold, struggling: true);
            Assert.IsTrue(hold.At(GrabStage.Choke).Struggling);
            Assert.IsTrue(hold.At(GrabStage.Choke).At(GrabStage.Hold).Struggling, "Easing off and closing again undoes nothing");
            GrabGrip loosened = new GrabGrip(HandSide.Left, GrabStage.Hold, struggling: true).At(GrabStage.Drag);
            Assert.AreEqual(HandSide.Left, loosened.Hand);
            Assert.IsFalse(loosened.Struggling);
        }

        [Test]
        public void TighterIsSlowerToCarryAndToGetOutOf()
        {
            Assert.AreEqual(1f, GrabRules.PaceAt(GrabStage.Drag));
            Assert.Less(GrabRules.PaceAt(GrabStage.Hold), GrabRules.PaceAt(GrabStage.Drag));
            Assert.Less(GrabRules.PaceAt(GrabStage.Choke), GrabRules.PaceAt(GrabStage.Hold));
            Assert.AreEqual(3f, GrabRules.ResistSeconds(GrabStage.Hold, exhausted: false));
            Assert.AreEqual(6f, GrabRules.ResistSeconds(GrabStage.Hold, exhausted: true));
            Assert.AreEqual(10f, GrabRules.ResistSeconds(GrabStage.Choke, exhausted: false));
        }

        [TestCase(0f, 0f, -0.65f, HandSide.Right)]
        [TestCase(0f, 0f, -0.65f, HandSide.Left)]
        [TestCase(37f, 0.4f, 0.5f, HandSide.Right)]
        [TestCase(180f, -0.6f, 0.1f, HandSide.Left)]
        public void SomeoneHeldIsSwungRoundTheHolder_ToTheSideAwayFromTheArm_NeverThroughThem(float yaw, float x, float z, HandSide hand)
        {
            Vector3 holder = new(3f, 0f, -2f);
            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Vector3 held = holder + new Vector3(x, 0.1f, z);
            float nearest = float.MaxValue;
            for (int i = 0; i < 60; i++)
            {
                held = Vector3.MoveTowards(held, GrabRules.HoldPoint(holder, forward, held, hand, 1f / 30f), 3.5f / 30f);
                nearest = Mathf.Min(nearest, new Vector2(held.x - holder.x, held.z - holder.z).magnitude);
            }

            Assert.Greater(nearest, GrabRules.HoldContact, "Round, not across");
            Vector3 from = Quaternion.Euler(0f, -yaw, 0f) * (held - holder);
            float away = hand == HandSide.Right ? -1f : 1f;
            Assert.AreEqual(away * GrabRules.HoldDistance * Mathf.Sin(GrabRules.HoldAngle * Mathf.Deg2Rad), from.x, 0.01f);
            Assert.AreEqual(GrabRules.HoldDistance * Mathf.Cos(GrabRules.HoldAngle * Mathf.Deg2Rad), from.z, 0.01f);
            Assert.AreEqual(0.1f, held.y, 0.0001f, "At their own height");
        }

        [Test]
        public void SomeoneHeldComesToFaceAsTheHolderDoes()
        {
            Vector3 facing = Vector3.back;
            for (int i = 0; i < 30; i++)
            {
                facing = Quaternion.AngleAxis(GrabRules.HoldTurn(facing, Vector3.right, 1f / 30f), Vector3.up) * facing;
            }

            Assert.Less(Vector3.Angle(facing, Vector3.right), 0.1f);
        }

        [Test]
        public void TheResistKeyWorksAtTheCuffsFirst()
        {
            Assert.AreEqual(ResistWay.Nothing, ResistInput.WayOut(cuffed: false, held: false));
            Assert.AreEqual(ResistWay.Hold, ResistInput.WayOut(cuffed: false, held: true));
            Assert.AreEqual(ResistWay.Cuffs, ResistInput.WayOut(cuffed: true, held: false));
            Assert.AreEqual(ResistWay.Cuffs, ResistInput.WayOut(cuffed: true, held: true));
        }

        [Test]
        public void TheResistKeyRollsAFireOutBeforeAnything_AndLeavesASeatLast()
        {
            Assert.AreEqual(ResistWay.Fire, ResistInput.WayOut(cuffed: true, held: false, canRoll: true, seated: true));
            Assert.AreEqual(ResistWay.Cuffs, ResistInput.WayOut(cuffed: true, held: false, seated: true));
            Assert.AreEqual(ResistWay.Seat, ResistInput.WayOut(cuffed: false, held: false, seated: true));
        }

        [Test]
        public void TheResistKeyWorksAtALockerDoorOnceTheHandsAreFree()
        {
            Assert.AreEqual(ResistWay.ShutIn, ResistInput.WayOut(cuffed: false, held: false, shutIn: true));
            Assert.AreEqual(ResistWay.Cuffs, ResistInput.WayOut(cuffed: true, held: false, shutIn: true));
        }

        [Test]
        public void TheVerbsTakeNoFreeHand_AndAreNeverAPlainClick()
        {
            foreach (System.Type verb in new[] { typeof(TightenGrabInteraction), typeof(ResistGrabInteraction) })
            {
                Assert.IsTrue(typeof(IHandsFreeInteraction).IsAssignableFrom(verb), verb.Name);
                Assert.IsTrue(typeof(IMenuOnlyInteraction).IsAssignableFrom(verb), verb.Name);
                Assert.IsTrue(typeof(IAnyIntentInteraction).IsAssignableFrom(verb), verb.Name);
            }
        }

        [Test]
        public void EveryLineOfAHoldHasItsText()
        {
            foreach (string line in new[]
            {
                GrabLines.Held, GrabLines.Tightening, GrabLines.Choked, GrabLines.Eased, GrabLines.Thrown, GrabLines.Crashed,
                GrabLines.Loosened, GrabLines.Struggling, GrabLines.BrokeFree, GrabLines.Slammed,
            })
            {
                StringAssert.Contains("{1}", ActionMessageKeys.EnglishFor(line), line);
            }

            foreach (string line in new[] { GrabLines.Held, GrabLines.Tightening, GrabLines.Choked, GrabLines.Thrown, GrabLines.Slammed })
            {
                Assert.IsTrue(ActionMessageKeys.IsHostile(line), $"The one held shouldn't miss {line}");
            }
        }

        [TestCase(GrabStage.Hold, 2f, 2f)]
        [TestCase(GrabStage.Hold, 9f, 3f)]
        [TestCase(GrabStage.Choke, 9f, 4f)]
        [TestCase(GrabStage.Choke, 0.2f, 1f)]
        public void AThrowGoesWhereItIsAimed_NoFurtherThanTheGripAllows(GrabStage stage, float aimed, float expected)
        {
            Vector3 thrower = new(1f, 0f, 2f);
            float distance = GrabRules.ThrowAt(thrower, Vector3.forward, thrower + new Vector3(aimed, 1.4f, 0f), stage, out Vector3 way);
            Assert.AreEqual(expected, distance, 0.001f);
            Assert.Less(Vector3.Angle(way, Vector3.right), 0.01f, "Along the deck, whatever the click's height");
            Assert.Greater(GrabRules.ThrowSpeed(distance), 0f);
        }

        [Test]
        public void AClickOnYourOwnFeetThrowsThemTheWayYouFace()
        {
            GrabRules.ThrowAt(Vector3.one, Vector3.left, Vector3.one, GrabStage.Hold, out Vector3 way);
            Assert.Less(Vector3.Angle(way, Vector3.left), 0.01f);
            Assert.AreEqual(0f, GrabRules.ThrowRange(GrabStage.Drag), "A plain drag throws nobody");
        }
    }
}
