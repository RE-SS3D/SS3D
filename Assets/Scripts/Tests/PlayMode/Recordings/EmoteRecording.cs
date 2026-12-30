#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Combat;
using SS3D.Systems.Comms;
using SS3D.Systems.Comms.Emotes;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Restraints;
using SS3D.Tests.Recording;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Tests.Recordings
{
    /// <summary>
    /// Emotes (comms.md §5a): typed and picked off the wheel, the seven gestures, the voices, someone else's, and one that bound
    /// hands stop.
    /// </summary>
    public sealed class EmoteRecording : Recording.Recording
    {
        // RuntimeStation's Crew Quarters: open floor from x 5 to 15 and z -12 to -2.
        private static readonly Vector3 OpenFloor = new(9.5f, 0f, -7f);

        // Longer than the wait between any two emotes, so none is refused for coming too soon.
        private const float BetweenEmotes = 2.4f;

        // The body faces the camera, near enough: an arm is judged from in front.
        private static readonly Shot[] Close =
        {
            new("Front", 25f, 6f, 2.4f, 0f), new("Side", 80f, 6f, 2.4f, 0f), Shot.GameView,
        };

        private Entity _person;

        protected override void Script()
        {
            Scene("Wave typed in chat", OpenFloor, Calm, TypedWave, Close);
            Scene("Salute from the wheel", OpenFloor, Calm, WheelSalute, Close);
            Scene("Clap", OpenFloor, Rested, () => Does(EmoteId.Clap, "Claps"), Close);
            Scene("Bow", OpenFloor, Calm, () => Does(EmoteId.Bow, "Bows"), new Shot("Side", 80f, 6f, 2.6f, 0.1f), Close[0], Shot.GameView);
            Scene("Nod", OpenFloor, Calm, () => Does(EmoteId.Nod, "Nods"), Close);
            Scene("Shake of the head", OpenFloor, Calm, () => Does(EmoteId.Shake, "Shakes their head"), Close);
            Scene("Shrug", OpenFloor, Calm, () => Does(EmoteId.Shrug, "Shrugs"), Close);
            Scene("Wave with a crowbar in each hand", OpenFloor, FullHands, () => Does(EmoteId.Wave, "Waves with full hands"), Close);
            Scene("Cough", OpenFloor, Rested, () => Voices(EmoteId.Cough, "Coughs, out loud"), Close);
            Scene("Scream", OpenFloor, LongRested, () => Voices(EmoteId.Scream, "Screams: that carries further"), Close);
            Scene("Someone else waves", OpenFloor, Someone, SomeoneWaves,
                new Shot("Front", 215f, 6f, 2.4f, 1.4f), new Shot("Side", 90f, 8f, 3f, 0.7f), Shot.GameView);
            Scene("Cuffed: no waving", OpenFloor, Cuffed, CuffedTries, Close);
        }

        private IEnumerator Calm()
        {
            BodyRestraint restraint = Body.GetComponent<BodyRestraint>();
            if (restraint.IsCuffed)
            {
                restraint.ServerRelease();
            }

            yield return SetIntent(IntentType.Help);
            UseRightHand();
        }

        /// <summary>The same take starts again sooner than a body may make the same noise.</summary>
        private IEnumerator Rested()
        {
            yield return Calm();
            yield return Hold(5f);
        }

        private IEnumerator LongRested()
        {
            yield return Rested();
            yield return Hold(6f);
        }

        private IEnumerator FullHands()
        {
            yield return Calm();
            Give(Items.Crowbar);
            Item second = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.Crowbar, Body.transform.position, Quaternion.identity);
            TwoHandedWeaponRules.FindHand(Body.GetComponent<Hands>(), HandSide.Left).Container.AddItem(second);
        }

        private IEnumerator Cuffed()
        {
            yield return Calm();
            Body.GetComponent<BodyRestraint>().ServerCuff();
            yield return Hold(0.8f);
        }

        private IEnumerator Someone()
        {
            yield return Calm();
            _person = Person(1.4f);
        }

        private IEnumerator TypedWave()
        {
            LocalSpeechBubbleController chat = Object.FindAnyObjectByType<LocalSpeechBubbleController>();
            Say("Types *wave in chat");
            foreach (string typed in new[] { "*", "*w", "*wa", "*wav", "*wave" })
            {
                chat.ComposeWith(typed, send: false);
                yield return Hold(0.12f);
            }

            yield return Hold(0.4f);
            Say("Waves, and everyone who sees it reads so", replay: true);
            chat.ComposeWith("*wave", send: true);
            yield return Hold(BetweenEmotes);
        }

        private IEnumerator WheelSalute()
        {
            RadialInteractionSubSystem wheel = SubSystems.Get<RadialInteractionSubSystem>();
            Say("Z opens the emote wheel");
            yield return Player.Tap(Key.Z);
            yield return WaitFor(() => wheel.IsOpen, "the wheel opens");
            yield return Hold(0.9f);
            Pick(wheel, EmoteText.Group(EmoteGroup.Gestures));
            yield return Hold(0.9f);
            Say("Picks Salute", replay: true);
            Pick(wheel, "Salute");
            yield return Hold(BetweenEmotes);
        }

        private IEnumerator Voices(EmoteId emote, string caption)
        {
            yield return Does(emote, caption);
            yield return Hold(1f);
        }

        private IEnumerator SomeoneWaves()
        {
            yield return Hold(0.5f);
            Say("Someone else waves", replay: true);
            // Nobody else can type in a round of one: their emote goes the way the server takes it.
            EmoteServer.Handle(_person.GetComponent<LocalSpeechEmitter>(), EmoteId.Wave);
            yield return Hold(BetweenEmotes);
        }

        private IEnumerator CuffedTries()
        {
            Say("Cuffed hands can't wave", replay: true);
            Body.GetComponent<LocalSpeechEmitter>().CmdEmote(EmoteId.Wave);
            yield return Hold(1.8f);
            yield return Does(EmoteId.Nod, "But a nod still works");
        }

        private IEnumerator Does(EmoteId emote, string caption)
        {
            Say(caption, replay: true);
            Body.GetComponent<LocalSpeechEmitter>().CmdEmote(emote);
            HumanoidEmoteGesture gesture = null;
            yield return Hold(0.3f);
            yield return WaitFor(() => !Body.TryGetComponent(out gesture) || gesture.Playing == EmoteGesture.None, $"the {emote} ends");
            yield return Hold(BetweenEmotes * 0.4f);
        }

        /// <summary>Clicks the petal that reads <paramref name="label"/>.</summary>
        private static void Pick(RadialInteractionSubSystem wheel, string label)
        {
            int petal = wheel.CurrentNodes.Select(node => node.Label).ToList().IndexOf(label);
            wheel.TrySelectPetalForTesting(petal);
        }
    }
}
#endif
