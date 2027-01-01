#if UNITY_EDITOR
using System.Collections;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Hunger;
using SS3D.Systems.Substances;
using SS3D.Tests.Recording;
using UnityEngine;

namespace SS3D.Tests.Recordings
{
    /// <summary>Feeding someone else and giving them a drink (hunger.md §3, chemistry.md §9).</summary>
    public sealed class FeedOtherRecording : Recording.Recording
    {
        // RuntimeStation's Crew Quarters: open floor from x 5 to 15 and z -12 to -2.
        private static readonly Vector3 Mark = new(8f, 0f, -7f);
        private static readonly Shot[] Angles = { new("Side", 75f, 8f, 2.7f, 0.5f), new("Over the shoulder", -145f, 18f, 2.7f, 0.5f), Shot.GameView };

        // Standing over someone who fell away from the mark, the body faces a quarter turn from the scene.
        private static readonly Shot[] OnTheFloor = { new("Side", 165f, 16f, 3.1f, 0f), new("Front", 125f, 24f, 3.1f, 0f), Shot.GameView };

        private const float ThreeSeconds = FeedOtherInteraction.Seconds;

        private Entity _person;

        protected override void Script()
        {
            Scene("Feed someone", Mark, () => Ready(Items.DonkPocket, 20), () => Gives("Click someone with food: a bite takes three seconds", "They get the bite"), Angles);
            Scene("Give someone a drink", Mark, () => Ready(Items.SodaCanCola, 0), () => Gives("The same with an open drink", "They get a gulp"), Angles);
            Scene("Feed someone unconscious", Mark, Unconscious, () => Gives("Someone unconscious is fed where they lie", "They get the bite"), OnTheFloor);
            Scene("Moving stops it", Mark, () => Ready(Items.DonkPocket, 20), StepsAway, Angles);
            Scene("Too full to eat", Mark, () => Ready(Items.DonkPocket, HungerState.Full), () => Gives("Someone who is full", "They won't take it"), Angles);
        }

        private IEnumerator Ready(string item, int hunger)
        {
            yield return SetIntent(IntentType.Help);
            _person = Person(0.95f);
            _person.GetComponent<HungerController>().ServerSet(hunger);
            if (Give(item).TryGetComponent(out SubstanceContainer can))
            {
                can.ServerOpen();
            }

            Player.Aim = () => _person.transform.position + (Vector3.up * 1.5f);
        }

        private IEnumerator Unconscious()
        {
            yield return Ready(Items.DonkPocket, 20);
            yield return Hold(0.3f);
            _person.GetComponent<HumanHealthController>().TickHealth(toxinIntake: HealthConstants.CriticalToxinConcentration + 5f);
            yield return Hold(3f);
            StandOver(_person);
            Player.Aim = () => Mouth.Of(_person.GetComponent<HumanoidRigReferences>());
            yield return Hold(0.4f);
        }

        private IEnumerator Gives(string start, string end)
        {
            yield return Hold(0.4f);
            Say(start, replay: true);
            yield return Player.Click();
            yield return Hold(ThreeSeconds + 0.1f);
            Say(end, replay: true);
            yield return Hold(2f);
        }

        private IEnumerator StepsAway()
        {
            yield return Hold(0.4f);
            Say("Feeding them");
            yield return Player.Click();
            yield return Hold(1.4f);
            Say("If either of you moves, it stops", replay: true);
            Player.Move = -Forward;
            yield return Hold(0.5f);
            Player.Move = Vector3.zero;
            yield return Hold(1.8f);
        }
    }
}
#endif
