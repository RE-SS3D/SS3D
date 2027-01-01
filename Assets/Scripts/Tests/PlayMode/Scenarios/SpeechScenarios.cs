using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Permissions;
using SS3D.Systems.Combat;
using SS3D.Systems.Comms;
using SS3D.Systems.Comms.Emotes;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: the server refuses speak, whisper, shout and radio from a critical or dead body and allows them again after treatment, and such a body has no typing dots (comms §speech gates, §5, LocalSpeechEmitter.CanSpeak; the old critical-speech pilot); radio is sent and heard only through a worn headset for its channel, and by ghosts without one, under the name on the ID the speaker presents or as Unknown (comms §6); only admins announce, from any body or none, to the same listeners (§8); a starred line is done and never said, a critical body only gasps, and no client can send its own words as an emote (§5a); what was heard is kept for the chat window (§9) · Not cheaper because: needs the server speech handlers, the body's health state and the host's receipt of each message together
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Speech)]
    public class SpeechScenarios : ScenarioFixture
    {
        private const string Probe = "scenario-speech-probe";
        private const int ProbesPerRound = 4;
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
                int keptBefore = KeptProbes(comms).Length;
                SendProbes(comms, emitter);
                yield return WaitFor(() => _heard == ProbesPerRound, "speak, whisper, shout and radio all arrive");
                string radio = comms.ChannelSettings.GetWritableRadioChannels()[0].ResolveRadioHeader();
                CollectionAssert.AreEquivalent(new[] { "LOCAL", "WHISPER", "SHOUT", radio }, KeptProbes(comms).Skip(keptBefore).ToArray(),
                    "the chat window's log keeps what was heard");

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

        // Player and device radio both follow the worn headset; a ghost hears every channel and can't talk on any (comms.md §6).
        [UnityTest]
        public IEnumerator Radio_FollowsTheWornHeadset_AndGhostsHearAll()
        {
            CommsSubSystem comms = SubSystems.Get<CommsSubSystem>();
            LocalSpeechEmitter emitter = Body.GetComponent<LocalSpeechEmitter>();
            List<string> heard = new();
            HashSet<string> crewNames = new();
            void Hear(CommsMessage message)
            {
                if (!message.Text.StartsWith(Probe)) return;
                string line = message.Text.Substring(Probe.Length + 1);
                heard.Add(line);
                if (line.StartsWith("crew")) crewNames.Add(message.Sender);
            }

            List<string> notices = new();
            void Notice(OocChatMessage message)
            {
                if (message.IsSystem && message.Text.StartsWith("You need a headset")) notices.Add(message.Text);
            }

            string Refusal(string channel) =>
                HeadsetRadio.RefusalNotice(comms.ChannelSettings.AllChannels.Single(candidate => candidate.name == channel));

            void SendAll()
            {
                heard.Clear();
                crewNames.Clear();
                notices.Clear();
                foreach (string channel in new[] { "Public", "Security", "Engineering" })
                {
                    comms.HandleRadioRequest(emitter, channel, $"{Probe} crew {channel}");
                    comms.SendDeviceRadio(channel, "Probe", $"{Probe} device {channel}");
                }
            }

            comms.OnCommsMessageReceived += Hear;
            comms.OocMessageReceived += Notice;
            try
            {
                List<AttachedContainer> ears = Body.GetComponent<HumanInventory>().Containers
                    .Where(worn => worn.ContainerType is ContainerType.EarLeft or ContainerType.EarRight).ToList();
                foreach (AttachedContainer ear in ears) ear.Dump();
                yield return WaitFor(() => ears.All(ear => !ear.Items.Any()), "the ears are bare");
                SendAll();
                yield return Hold(1f);
                CollectionAssert.IsEmpty(heard, "No headset, no radio");
                CollectionAssert.AreEquivalent(new[] { Refusal("Public"), Refusal("Security"), Refusal("Engineering") }, notices, "Each refused line gets a notice");

                AttachedContainer left = ears.Single(ear => ear.ContainerType == ContainerType.EarLeft);
                SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.HeadsetSecurity, left);
                yield return WaitFor(() => left.Items.Any(), "a security headset is worn");
                SendAll();
                yield return Hold(1f);
                CollectionAssert.AreEquivalent(
                    new[] { "crew Public", "device Public", "crew Security", "device Security" }, heard, "The security headset's channels only");
                CollectionAssert.AreEquivalent(new[] { Refusal("Engineering") }, notices, "Only the channel it lacks is refused");
                CollectionAssert.AreEquivalent(new[] { Body.Mind.DisplayName }, crewNames, "The radio names the card they spawned with");

                AttachedContainer idSlot = Body.GetComponent<HumanInventory>().Containers.Single(worn => worn.ContainerType == ContainerType.Identification);
                idSlot.Dump();
                yield return WaitFor(() => !idSlot.Items.Any(), "the ID is off");
                SendAll();
                yield return Hold(1f);
                CollectionAssert.AreEquivalent(new[] { HeadsetRadio.UnknownSender }, crewNames, "No ID, no name on the radio");

                yield return Console.Expect($"kill {ServerHelpers.LocalCkey}", "Player killed");
                yield return WaitFor(() => HostEntity != null && HostEntity != Body, "the player is a ghost");
                SendAll();
                yield return Hold(1f);
                CollectionAssert.AreEquivalent(
                    new[] { "device Public", "device Security", "device Engineering" }, heard, "A ghost hears every channel, and its corpse can't talk");
            }
            finally
            {
                comms.OnCommsMessageReceived -= Hear;
                comms.OocMessageReceived -= Notice;
            }
        }

        // /announce needs an admin, not a body or headset; hearing it takes any headset, or being a ghost (comms.md §8).
        [UnityTest]
        public IEnumerator Announcement_AdminsOnly_HeardWithAHeadsetOrAsAGhost()
        {
            CommsSubSystem comms = SubSystems.Get<CommsSubSystem>();
            PermissionSubSystem permissions = SubSystems.Get<PermissionSubSystem>();
            Assert.IsTrue(permissions.TryGetUserRole(ServerHelpers.LocalCkey, out ServerRoleTypes original), "The host has a role");
            string character = Body.Mind.DisplayName;
            List<CommsMessage> heard = new();
            int refusals = 0;
            void Hear(CommsMessage message)
            {
                if (message.Text.StartsWith(Probe)) heard.Add(message);
            }

            void Notice(OocChatMessage message)
            {
                if (message.Text == AnnounceCommand.RefusedNotice) refusals++;
            }

            comms.OnCommsMessageReceived += Hear;
            comms.OocMessageReceived += Notice;
            try
            {
                List<AttachedContainer> ears = Body.GetComponent<HumanInventory>().Containers
                    .Where(worn => worn.ContainerType is ContainerType.EarLeft or ContainerType.EarRight).ToList();
                foreach (AttachedContainer ear in ears) ear.Dump();
                AttachedContainer left = ears.Single(ear => ear.ContainerType == ContainerType.EarLeft);
                SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.Headset, left);
                yield return WaitFor(() => left.Items.Any(), "a plain headset is worn");

                permissions.ChangeUserPermission(ServerHelpers.LocalCkey, ServerRoleTypes.User);
                AnnounceCommand.Request(Probe + " player");
                yield return WaitFor(() => refusals == 1, "a player is told only admins announce");
                yield return Hold(0.5f);
                Assert.IsEmpty(heard, "A player's announcement goes nowhere");

                permissions.ChangeUserPermission(ServerHelpers.LocalCkey, ServerRoleTypes.Administrator);
                AnnounceCommand.SendChatTab(comms, OocChannel.Ooc, "/announce " + Probe + " admin");
                yield return WaitFor(() => heard.Count == 1, "an admin's announcement reaches a plain headset");
                Assert.AreEqual(CommsChannelKind.Announcement, heard[0].Kind);
                Assert.AreEqual(character, heard[0].Sender, "A living admin signs as their character");

                left.Dump();
                yield return WaitFor(() => !left.Items.Any(), "the headset is off");
                AnnounceCommand.Request(Probe + " bare");
                yield return Hold(1f);
                Assert.AreEqual(1, heard.Count, "No headset, no announcement");

                yield return Console.Expect($"kill {ServerHelpers.LocalCkey}", "Player killed");
                yield return WaitFor(() => HostEntity != null && HostEntity != Body, "the admin is a ghost");
                AnnounceCommand.Request(Probe + " ghost");
                yield return WaitFor(() => heard.Count == 2, "a ghost admin announces, and hears it");
                Assert.AreEqual(AnnouncementSignature.CentralCommandSender, heard[1].Sender, "A ghost's character isn't named");
            }
            finally
            {
                comms.OnCommsMessageReceived -= Hear;
                comms.OocMessageReceived -= Notice;
                permissions.ChangeUserPermission(ServerHelpers.LocalCkey, original);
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

        // *wave typed in chat reaches everyone as an emote and raises the arm; the rest is refused or said plainly (comms.md §5a).
        [UnityTest]
        public IEnumerator StarredLine_IsAnEmote_NeverSaid()
        {
            CommsSubSystem comms = SubSystems.Get<CommsSubSystem>();
            LocalSpeechBubbleController bubbles = Object.FindAnyObjectByType<LocalSpeechBubbleController>();
            LocalSpeechEmitter emitter = Body.GetComponent<LocalSpeechEmitter>();
            Animator animator = Body.GetComponent<Animator>();
            List<EmoteId> done = new();
            List<SpeechMode> said = new();
            void See(EmoteDefinition emote, EmoteHow how) => done.Add(emote.Id);
            void Hear(Entity speaker, SpeechEvent speech) => said.Add(speech.Mode);

            emitter.EmoteReceived += See;
            comms.OnLocalSpeechReceived += Hear;
            try
            {
                bubbles.ComposeWith("*wave", true);
                yield return WaitFor(() => done.Count == 1, "the wave arrives");
                Assert.AreEqual(EmoteId.Wave, done[0]);
                HumanoidEmoteGesture gesture = Body.GetComponent<HumanoidEmoteGesture>();
                yield return WaitFor(() => gesture.ArmWeight > 0.95f, "the arm is up");
                yield return null;
                bool left = gesture.Side == HandSide.Left;
                float hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand).position.y;
                float shoulder = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm).position.y;
                Assert.Greater(hand, shoulder + 0.1f, "the hand waves above the shoulder");
                yield return WaitFor(() => gesture.Playing == EmoteGesture.None, "the wave is over");

                MakeCritical(Body);
                emitter.CmdEmote(EmoteId.Nod);
                emitter.CmdEmote(EmoteId.Gasp);
                yield return WaitFor(() => done.Count == 2, "a critical body still gasps");
                Assert.AreEqual(EmoteId.Gasp, done[1], "and does nothing else");
                Assert.IsEmpty(said, "no emote is said aloud");

                yield return HealFully();
                emitter.CmdSpeak(Probe + " forged", SpeechMode.Emote);
                yield return WaitFor(() => said.Count == 1, "words sent as an emote arrive");
                Assert.AreEqual(SpeechMode.Speak, said[0], "as plain speech");
            }
            finally
            {
                emitter.EmoteReceived -= See;
                comms.OnLocalSpeechReceived -= Hear;
            }
        }

        // A shrug leaves arms alone that can't do it, and the wheel never takes the click a readied throw waits for (comms.md §5a).
        [UnityTest]
        public IEnumerator Shrug_WithBothHandsOnAGun_IsTheShouldersOnly_AndNoWheelOpensOverAThrow()
        {
            LocalSpeechBubbleController bubbles = Object.FindAnyObjectByType<LocalSpeechBubbleController>();
            RadialInteractionSubSystem wheel = SubSystems.Get<RadialInteractionSubSystem>();
            CombatInteractionNetwork combat = Body.GetComponent<CombatInteractionNetwork>();
            Hands hands = Body.GetComponent<Hands>();
            // The wheel opens at the cursor, and a batch run may have no mouse.
            Mouse added = Mouse.current == null ? InputSystem.AddDevice<Mouse>() : null;
            HumanoidBodyStateMachine stance = Body.GetComponent<HumanoidBodyStateMachine>();
            Item gun = null;
            HandsPushed pushed = null;
            try
            {
                EmptyHands(Body);
                gun = SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.M4, hands.SelectedHand.Container);
                yield return Hold(0.3f);
                hands.CmdSetTwoHandGrip(true);
                yield return WaitFor(() => TwoHandedWeaponRules.TryGetGrippedItem(hands, out _, out _), "both hands are on the gun");
                // Lowered, the gun is in the one hand and the other hangs free.
                stance.CmdSetCombatMode(HumanoidCombatMode.Ranged);
                yield return Hold(2f);
                Animator body = Body.GetComponent<Animator>();
                Transform left = body.GetBoneTransform(HumanBodyBones.LeftHand);
                Transform right = body.GetBoneTransform(HumanBodyBones.RightHand);
                Vector3 grip = right.InverseTransformPoint(left.position);
                bubbles.ComposeWith("*shrug", true);
                yield return WaitFor(() => Body.TryGetComponent(out HumanoidEmoteGesture shrug) && shrug.Weight > 0.9f, "the shoulders lift");
                HumanoidEmoteGesture gesture = Body.GetComponent<HumanoidEmoteGesture>();
                Assert.AreEqual(EmoteGesture.Shrug, gesture.Playing);
                Assert.AreEqual(0f, gesture.ArmWeight, "the arms stay out of it");
                float parted = 0f;
                while (gesture.Playing != EmoteGesture.None)
                {
                    parted = Mathf.Max(parted, Vector3.Distance(right.TransformPoint(grip), left.position));
                    yield return null;
                }

                Assert.That(parted, Is.LessThan(0.01f), "and the other hand stays where it held the gun");

                pushed = Body.gameObject.AddComponent<HandsPushed>();
                pushed.Watch(left, right);
                yield return ShrugThenTurnTo(HumanoidCombatMode.Peaceful, "lowered");
                yield return ShrugThenTurnTo(HumanoidCombatMode.Ranged, "raised");

                combat.SetThrowMode(true);
                Assert.IsTrue(combat.ThrowModeActive, "a throw is readied");
                bubbles.ComposeWith("*help", true);
                yield return Hold(0.2f);
                Assert.IsFalse(wheel.IsOpen, "the click is the throw's");
                combat.SetThrowMode(false);
                bubbles.ComposeWith("*help", true);
                yield return WaitFor(() => wheel.IsOpen, "without it the wheel opens");
            }
            finally
            {
                combat.SetThrowMode(false);
                wheel.Close();
                stance.CmdSetCombatMode(HumanoidCombatMode.Peaceful);
                if (pushed != null)
                {
                    pushed.Remove();
                }

                if (gun != null)
                {
                    gun.Delete();
                }

                if (added != null)
                {
                    InputSystem.RemoveDevice(added);
                }
            }

            IEnumerator ShrugThenTurnTo(HumanoidCombatMode mode, string how)
            {
                HumanoidEmoteGesture gesture = Body.GetComponent<HumanoidEmoteGesture>();
                yield return Hold(1f);
                pushed.Forget();
                bubbles.ComposeWith("*shrug", true);
                yield return WaitFor(() => gesture.Playing == EmoteGesture.Shrug && gesture.Weight > 0.5f, "a shrug starts");
                stance.CmdSetCombatMode(mode);
                yield return WaitFor(() => gesture.Playing == EmoteGesture.None, "and ends");
                Assert.That(pushed.Furthest, Is.GreaterThan(0.03f), $"the shoulders lift the hands of a gun being {how}");
                Assert.That(pushed.Jump(EmoteCrossOverSeconds), Is.LessThan(0.01f), $"and no hand jumps as it is {how}");
            }
        }

        /// <summary>As <c>HumanoidEmoteGesture.LetGoSeconds</c>.</summary>
        private const float EmoteCrossOverSeconds = 0.2f;

        /// <summary>How far an emote moves the hands from where the rest of the body's pose has them, frame by frame.</summary>
        [DefaultExecutionOrder(29)]
        private sealed class HandsPushed : MonoBehaviour
        {
            private readonly List<(float Seconds, float Moved)> _frames = new();
            private readonly Vector3[] _pushed = new Vector3[2];
            private HandsUnpushed _before;
            private Transform[] _hands;
            private bool _hasLast;

            /// <summary>The furthest it moved one, metres.</summary>
            public float Furthest { get; private set; }

            public void Watch(Transform left, Transform right)
            {
                _hands = new[] { left, right };
                _before = gameObject.AddComponent<HandsUnpushed>();
                _before.Hands = _hands;
            }

            public void Forget()
            {
                _frames.Clear();
                Furthest = 0f;
                _hasLast = false;
            }

            /// <summary>The most a hand moved in one frame beyond what easing over <paramref name="seconds"/> explains, metres.</summary>
            public float Jump(float seconds) => _frames.Max(frame => frame.Moved - (3f * Furthest * frame.Seconds / seconds));

            public void Remove()
            {
                Destroy(_before);
                Destroy(this);
            }

            private void LateUpdate()
            {
                float moved = 0f;
                for (int i = 0; i < _hands.Length; i++)
                {
                    Vector3 now = _hands[i].position - _before.At[i];
                    moved = Mathf.Max(moved, Vector3.Distance(now, _pushed[i]));
                    Furthest = Mathf.Max(Furthest, now.magnitude);
                    _pushed[i] = now;
                }

                if (_hasLast)
                {
                    _frames.Add((Time.deltaTime, moved));
                }

                _hasLast = true;
            }
        }

        /// <summary>Where the hands are before an emote poses them.</summary>
        [DefaultExecutionOrder(27)]
        private sealed class HandsUnpushed : MonoBehaviour
        {
            public readonly Vector3[] At = new Vector3[2];
            public Transform[] Hands;

            private void LateUpdate()
            {
                for (int i = 0; i < At.Length; i++)
                {
                    At[i] = Hands[i].position;
                }
            }
        }

        private static void SendProbes(CommsSubSystem comms, LocalSpeechEmitter emitter)
        {
            comms.HandleSpeakRequest(emitter, Probe + " speak", SpeechMode.Speak);
            comms.HandleSpeakRequest(emitter, Probe + " whisper", SpeechMode.Whisper);
            comms.HandleSpeakRequest(emitter, Probe + " shout", SpeechMode.Shout);
            comms.HandleRadioRequest(emitter, comms.ChannelSettings.GetWritableRadioChannels()[0].Id, Probe + " radio");
        }

        /// <summary>The tags of the probes in the chat window's log (comms.md §9); a shout is kept in capitals, as it shows.</summary>
        private static string[] KeptProbes(CommsSubSystem comms) => comms.OocLog
            .Where(line => line.Text.StartsWith(Probe, System.StringComparison.OrdinalIgnoreCase)).Select(OocChatFormat.Tag).ToArray();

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
