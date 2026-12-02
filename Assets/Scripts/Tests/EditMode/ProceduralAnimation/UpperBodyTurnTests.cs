using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;

namespace EditorTests
{
    // Guards: the upper body's turn lead: the head gets there first, then the chest, then the spine, none faster than its
    // turn rate, and none further from the body than the lead allows · Not cheaper because: pure maths with no scene
    public class UpperBodyTurnTests
    {
        private const float Dt = 1f / 60f;

        [Test]
        public void AFlippedInput_TurnsTheHeadFirst_NeverFasterThanItsRate()
        {
            ProceduralBodySettings settings = new();
            UpperBodyTurn turn = new();
            turn.Reset(0f);
            float last = 0f;
            for (int i = 0; i < 60; i++)
            {
                turn.Step(0f, 60f, settings, Dt);
                Assert.That((turn.Head - last) / Dt, Is.LessThanOrEqualTo(settings.HeadTurnRate + 1f), "The head never whips");
                Assert.That(turn.Head, Is.GreaterThanOrEqualTo(turn.Chest), "The head is ahead of the chest");
                Assert.That(turn.Chest, Is.GreaterThanOrEqualTo(turn.Spine), "The chest is ahead of the spine");
                last = turn.Head;
            }

            Assert.That(turn.Head, Is.EqualTo(60f * settings.TurnLeadHead).Within(0.5f), "It settles on the lead");
        }

        [Test]
        public void ABodySpinningFasterThanTheNeck_KeepsTheHeadWithinTheLead()
        {
            ProceduralBodySettings settings = new();
            UpperBodyTurn turn = new();
            turn.Reset(0f);
            float root = 0f;
            for (int i = 0; i < 60; i++)
            {
                root = Mathf.Repeat(root + (900f * Dt), 360f);
                turn.Step(root, 0f, settings, Dt);
                Assert.That(Mathf.Abs(turn.Head), Is.LessThanOrEqualTo(settings.MaxTurnLead + 0.01f));
            }
        }
    }
}
