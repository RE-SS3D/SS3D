using System;
using System.Collections;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Comms;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:typing-dots (comms.md §5, someone typing): two players stand together and write in their own
    /// compose boxes; each step reads the dots the other one's screen really shows. Covers the states live, a line taking the
    /// dots' place, a client that joins while someone writes, and a writer whose connection drops.
    /// </summary>
    public sealed class TypingAutomation : IRemoteProofSteps
    {
        private const string Typing = "typing";
        private const string Radio = "radio";
        private const string Paused = "paused";
        private const string None = "none";

        private const string Draft = "Can anyone";
        private const string RadioDraft = "/eng need a welder";
        private const string Line = "Can you hear me?";

        /// <summary>How long a state stays up for the other player to read, seconds.</summary>
        private const float ShowSeconds = 4f;

        /// <summary>Time between two key presses, seconds.</summary>
        private const float KeySeconds = 0.5f;

        /// <summary>How long no dots may come back after a line took their place, seconds.</summary>
        private const float QuietSeconds = 1.5f;

        // In the test room's middle room, side by side to the camera: one in front of the other stands beside the other's
        // camera, off that screen, and a head off the screen has no dots.
        private static readonly Vector3 HostSpot = new(-1.5f, 0f, 0.2f);
        private static readonly Vector3 ClientSpot = new(0f, 0f, 0.2f);

        private static VisualElement Overlay =>
            SubSystems.TryGet(out UiShellSubSystem shell) && shell.TryGetLayer(UiLayer.Overlay, out VisualElement layer)
                ? layer.Q("local-speech-overlay")
                : null;

        public bool Handles(string opcode) => opcode is "typing_meet" or "typing_show" or "typing_say"
            or "typing_until_answered" or "assert_dots" or "assert_dots_give_way";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "typing_meet" => Meet(),
            "typing_show" => Show(args[0], timeoutSeconds),
            "typing_say" => Say(timeoutSeconds),
            "typing_until_answered" => WriteUntilAnswered(timeoutSeconds),
            "assert_dots" => AssertDots(args[0], timeoutSeconds),
            "assert_dots_give_way" => AssertGiveWay(timeoutSeconds),
            _ => throw new InvalidOperationException($"TypingAutomation has no step {opcode}"),
        };

        /// <summary>Server: stands the two players side by side, facing each other.</summary>
        private static IEnumerator Meet()
        {
            Entity client = SubSystems.Get<EntitySubSystem>().SpawnedPlayers
                .FirstOrDefault(body => body != null && !body.IsOwner && body.Owner.IsValid);
            if (client == null)
                throw new InvalidOperationException("typing_meet: no remote body");

            StandAt(OwnBody(), HostSpot, Vector3.right);
            StandAt(client, ClientSpot, Vector3.left);
            yield return new WaitForSeconds(1f);
        }

        /// <summary>Writes a line in this player's compose box until the server has the state, then keeps it up. The box stays open.</summary>
        private static IEnumerator Show(string state, float timeoutSeconds)
        {
            TypingState wanted = state switch
            {
                Typing => TypingState.Typing,
                Radio => TypingState.RadioTyping,
                Paused => TypingState.Paused,
                _ => throw new InvalidOperationException($"typing_show takes {Typing}, {Radio} or {Paused}, not {state}"),
            };

            string draft = state == Radio ? RadioDraft : Draft;
            Open(draft);
            LocalSpeechEmitter own = OwnBody().GetComponent<LocalSpeechEmitter>();
            float shownSince = -1f;
            float start = Time.time;
            float nextKey = start + KeySeconds;
            while (shownSince < 0f || Time.time - shownSince < ShowSeconds)
            {
                if (state != Paused && Time.time >= nextKey)
                {
                    nextKey = Time.time + KeySeconds;
                    draft += "a";
                    Write(draft);
                }

                if (shownSince < 0f && own.Typing == wanted)
                    shownSince = Time.time;

                if (shownSince < 0f && Time.time - start > timeoutSeconds)
                    throw new TimeoutException($"typing_show {state}: the server still has {own.Typing} after {timeoutSeconds}s");

                yield return null;
            }

            TestSignal.Emit(nameof(TypingAutomation), "TypingShown", state);
        }

        /// <summary>Sends a line from the open box.</summary>
        private static IEnumerator Say(float timeoutSeconds)
        {
            Compose().ComposeWith(Line, send: true);
            LocalSpeechEmitter own = OwnBody().GetComponent<LocalSpeechEmitter>();
            yield return Wait(() => own.Typing == TypingState.None, timeoutSeconds, "typing_say: the dots to go once the line is sent");
            TestSignal.Emit(nameof(TypingAutomation), "LineSent");
        }

        /// <summary>
        /// Host: once the client has left, starts a line and keeps writing until the client, back again, writes one too. Its
        /// copy of the host's state can then only be the one it joined with.
        /// </summary>
        private static IEnumerator WriteUntilAnswered(float timeoutSeconds)
        {
            yield return Wait(() => RemoteClients() == 0, timeoutSeconds, "typing_until_answered: the client to leave");
            LocalSpeechEmitter own = OwnBody().GetComponent<LocalSpeechEmitter>();
            string draft = Draft;
            Open(draft);
            yield return Wait(() => own.Typing == TypingState.Typing, timeoutSeconds, "typing_until_answered: the server to have the dots");
            if (RemoteClients() > 0)
                throw new InvalidOperationException("typing_until_answered: the client was back before the host wrote");

            float start = Time.time;
            while (Look() != Typing)
            {
                if (Time.time - start > timeoutSeconds)
                    throw new TimeoutException($"typing_until_answered: this screen shows {Look()} over the client after {timeoutSeconds}s");

                if (draft.Length < 60)
                    draft += "a";
                Write(draft);
                yield return new WaitForSeconds(KeySeconds);
            }

            Compose().ComposeWith(string.Empty, send: true); // An empty line only closes the box.
            TestSignal.Emit(nameof(TypingAutomation), "TypingAnswered");
        }

        /// <summary>The other player's dots show on this screen in that state, or (<c>none</c>) are gone.</summary>
        private static IEnumerator AssertDots(string state, float timeoutSeconds)
        {
            if (state is not (Typing or Radio or Paused or None))
                throw new InvalidOperationException($"assert_dots takes {Typing}, {Radio}, {Paused} or {None}, not {state}");

            float start = Time.time;
            while (Look() != state)
            {
                if (Time.time - start > timeoutSeconds)
                    throw new TimeoutException($"assert_dots {state}: this screen shows {Look()} after {timeoutSeconds}s");

                yield return null;
            }

            TestSignal.Emit(nameof(TypingAutomation), "DotsSeen", state);
        }

        /// <summary>The other player's line comes up where their dots were: never both at once, and the dots stay away.</summary>
        private static IEnumerator AssertGiveWay(float timeoutSeconds)
        {
            if (Look() == None)
                throw new InvalidOperationException("assert_dots_give_way: no dots show before the line");

            yield return Wait(() => ShowsLine(Line), timeoutSeconds, "assert_dots_give_way: the line");
            float start = Time.time;
            while (Time.time - start < QuietSeconds)
            {
                if (Look() != None)
                    throw new InvalidOperationException($"assert_dots_give_way: dots show {Time.time - start:F2} s after the line came up");

                yield return null;
            }

            TestSignal.Emit(nameof(TypingAutomation), "DotsGaveWay");
        }

        /// <summary>Opens the box as voice typing does, since a script can't press the key: it works out the channels first.</summary>
        private static void Open(string draft)
        {
            Compose().BeginVoice();
            Write(draft);
        }

        private static void Write(string draft) => Compose().ComposeWith(draft, send: false);

        private static LocalSpeechBubbleController Compose() => SceneRegistry<LocalSpeechBubbleController>.Count > 0
            ? SceneRegistry<LocalSpeechBubbleController>.All[0]
            : throw new InvalidOperationException("TypingAutomation: this process has no compose box");

        /// <summary>What this screen shows over the other player: one of the states, or <c>fading</c> while the dots come in.</summary>
        private static string Look()
        {
            VisualElement dots = Overlay?.Q(className: "comms-subtitle--typing-shown");
            if (dots == null)
                return None;

            if (!(dots.worldBound.width > 0f) || dots.resolvedStyle.opacity < 0.9f)
                return "fading";

            if (dots.ClassListContains("comms-subtitle--paused"))
                return Paused;

            return dots.Q(className: "comms-subtitle__icon--radio").resolvedStyle.display == DisplayStyle.Flex ? Radio : Typing;
        }

        private static bool ShowsLine(string text) => Overlay != null && Overlay.Query<Label>().ToList()
            .Any(label => label.text.Contains(text) && label.resolvedStyle.display == DisplayStyle.Flex && label.worldBound.width > 0f);

        private static void StandAt(Entity body, Vector3 at, Vector3 facing)
        {
            at.y = body.transform.position.y;
            BodyMover.ServerTeleport(body.gameObject, at, Quaternion.LookRotation(facing));
        }

        private static Entity OwnBody() =>
            SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity)
                ? entity
                : throw new InvalidOperationException("TypingAutomation: this process has no body");

        private static int RemoteClients() => InstanceFinder.ServerManager.Clients.Values.Count(client => !client.IsLocalClient);

        private static IEnumerator Wait(Func<bool> condition, float timeoutSeconds, string label)
        {
            float start = Time.time;
            while (!condition())
            {
                if (Time.time - start > timeoutSeconds)
                    throw new TimeoutException($"Timed out after {timeoutSeconds}s waiting for {label}");

                yield return null;
            }
        }
    }
}
