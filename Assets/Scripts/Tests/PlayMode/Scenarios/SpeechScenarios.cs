using System.Collections;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Comms;
using SS3D.Systems.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: the server refuses speak, whisper, shout, radio and announcements from a critical or dead body and allows them again after treatment, and such a body has no typing dots (comms §speech gates, §5, LocalSpeechEmitter.CanSpeak; the old critical-speech pilot) · Not cheaper because: needs the server speech handlers, the body's health state and the host's receipt of each message together
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Speech)]
    public class SpeechScenarios : ScenarioFixture
    {
        private const string Probe = "scenario-speech-probe";
        private const int ProbesPerRound = 5;
        private int _heard;

        [UnityTest]
        public IEnumerator CriticalAndDead_RefuseSpeech_TreatmentRestoresIt()
        {
            CommsSubSystem comms = SubSystems.Get<CommsSubSystem>();
            comms.OnLocalSpeechReceived += OnLocalSpeech;
            comms.OnCommsMessageReceived += OnCommsMessage;
            try
            {
                LocalSpeechEmitter emitter = Body.GetComponent<LocalSpeechEmitter>();
                Assert.IsTrue(emitter.CanSpeak, "A healthy body can speak");
                SendProbes(comms, emitter);
                yield return WaitFor(() => _heard == ProbesPerRound, "speak, whisper, shout, radio and announcement all arrive");

                emitter.CmdReportTyping(TypingState.Typing);
                yield return WaitFor(() => emitter.Typing == TypingState.Typing, "a healthy body shows its typing dots");

                MakeCritical(Body);
                Assert.IsFalse(emitter.CanSpeak, "A critical body cannot speak");
                Assert.AreEqual(TypingState.None, emitter.Typing, "A critical body has no typing dots");
                emitter.CmdReportTyping(TypingState.Paused);
                SendProbes(comms, emitter);
                yield return Hold(1f);
                Assert.AreEqual(ProbesPerRound, _heard, "Nothing a critical body says is delivered");

                yield return HealFully();
                Assert.IsTrue(emitter.CanSpeak, "Treatment restores speech");
                Assert.AreEqual(TypingState.None, emitter.Typing, "The server took no typing report from a critical body");
                SendProbes(comms, emitter);
                yield return WaitFor(() => _heard == 2 * ProbesPerRound, "speech arrives again after treatment");

                yield return Console.Expect($"kill {ServerHelpers.LocalCkey}", "Player killed");
                Assert.IsFalse(emitter.CanSpeak, "A dead body cannot speak");
                SendProbes(comms, emitter);
                yield return Hold(1f);
                Assert.AreEqual(2 * ProbesPerRound, _heard, "Nothing a corpse says is delivered");
            }
            finally
            {
                comms.OnLocalSpeechReceived -= OnLocalSpeech;
                comms.OnCommsMessageReceived -= OnCommsMessage;
            }
        }

        // A voice line is sent when its words are ready, so a Shift or Ctrl the player holds by then for something else would whisper or shout it (comms.md §5).
        [UnityTest]
        public IEnumerator VoiceLine_IsSpoken_WithShiftOrCtrlHeld()
        {
            CommsSubSystem comms = SubSystems.Get<CommsSubSystem>();
            LocalSpeechBubbleController bubbles = Object.FindAnyObjectByType<LocalSpeechBubbleController>();
            SpeechMode? said = null;
            void Hear(Entity speaker, SpeechEvent speech)
            {
                if (speech.Text.StartsWith(Probe)) said = speech.Mode;
            }

            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            comms.OnLocalSpeechReceived += Hear;
            try
            {
                foreach (Key held in new[] { Key.LeftShift, Key.LeftCtrl })
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(held));
                    yield return WaitFor(() => Keyboard.current == keyboard && ComposeKeys.Mode() != SpeechMode.Speak, $"{held} is held");

                    said = null;
                    bubbles.BeginVoice();
                    bubbles.ComposeWith(Probe + " voice", true);
                    yield return WaitFor(() => said.HasValue, "the voice line arrives");
                    Assert.AreEqual(SpeechMode.Speak, said, $"with {held} held");
                }
            }
            finally
            {
                comms.OnLocalSpeechReceived -= Hear;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
            }
        }

        private static void SendProbes(CommsSubSystem comms, LocalSpeechEmitter emitter)
        {
            comms.HandleSpeakRequest(emitter, Probe + " speak", SpeechMode.Speak);
            comms.HandleSpeakRequest(emitter, Probe + " whisper", SpeechMode.Whisper);
            comms.HandleSpeakRequest(emitter, Probe + " shout", SpeechMode.Shout);
            comms.HandleRadioRequest(emitter, comms.ChannelSettings.GetWritableRadioChannels()[0].Id, Probe + " radio");
            comms.HandleAnnouncementRequest(emitter, Probe + " announcement");
        }

        private void OnLocalSpeech(Entity speaker, SpeechEvent speech)
        {
            if (speech.Text.StartsWith(Probe))
                _heard++;
        }

        private void OnCommsMessage(CommsMessage message)
        {
            if (message.Text.StartsWith(Probe))
                _heard++;
        }
    }
}
