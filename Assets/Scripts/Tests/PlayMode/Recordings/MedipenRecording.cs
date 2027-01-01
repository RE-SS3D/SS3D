#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Tests.Recording;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Tests.Recordings
{
    /// <summary>The emergency medipen (chemistry.md §9): into yourself, into someone standing, and into someone dying.</summary>
    public sealed class MedipenRecording : Recording.Recording
    {
        // RuntimeStation's Crew Quarters: open floor from x 5 to 15 and z -12 to -2.
        private static readonly Vector3 Mark = new(8f, 0f, -7f);
        private static readonly Shot[] Angles = { new("Side", 75f, 8f, 2.6f, 0.4f), new("Front", 35f, 16f, 2.6f, 0.4f), Shot.GameView };
        // Standing over someone who fell away from the mark, the body faces a quarter turn from the scene.
        private static readonly Shot[] OnTheFloor = { new("Side", 165f, 16f, 3.1f, 0f), new("Front", 125f, 24f, 3.1f, 0f), Shot.GameView };

        private Entity _person;

        protected override void Script()
        {
            Scene("Inject yourself", Mark, () => Ready(null), Yourself, Angles);
            Scene("Inject someone else", Mark, () => Ready(() => _person = Person(1f)), SomeoneElse, Angles);
            Scene("Inject someone dying", Mark, SomeoneDying, Dying, OnTheFloor);
        }

        private IEnumerator Ready(System.Action place)
        {
            yield return SetIntent(IntentType.Help);
            place?.Invoke();
            Give(Items.EpinephrineMedipen);
            Player.Aim = () => Body.transform.position + (Forward * 1.5f);
        }

        private IEnumerator SomeoneDying()
        {
            yield return Ready(() => _person = Person(1.1f));
            yield return Hold(0.3f);
            _person.GetComponent<HumanHealthController>().TickHealth(toxinIntake: HealthConstants.CriticalToxinConcentration + 5f);
            yield return Hold(3f);
            StandOver(_person);
            yield return Hold(0.4f);
        }

        private IEnumerator Yourself()
        {
            yield return Hold(0.4f);
            Say("Use the pen in your hand (E): the whole dose at once", replay: true);
            yield return Player.Tap(Key.E);
            yield return Hold(2f);
        }

        private IEnumerator SomeoneElse()
        {
            Player.Aim = () => _person.transform.position + (Vector3.up * 1.25f);
            yield return Hold(0.4f);
            Say("Click someone: it goes into them, with no wait", replay: true);
            yield return Player.Click();
            yield return Hold(2.2f);
        }

        private IEnumerator Dying()
        {
            Transform chest = _person.GetComponentsInChildren<Transform>().First(bone => bone.name == "chest");
            Player.Aim = () => chest.position;
            yield return Hold(0.6f);
            Say("For someone dying, in anyone's hands", replay: true);
            yield return Player.Click();
            yield return Hold(2.4f);
        }
    }
}
#endif
