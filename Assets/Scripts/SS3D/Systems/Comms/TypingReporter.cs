using System;
using SS3D.Systems.Comms.UI;
using SS3D.Systems.Entities;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Works out from the local player's compose box (or voice typing) what the others should see over their head, and tells
    /// the server when it changes. Nothing is reported for a line that isn't said in the world: OOC, LOOC, dead chat, admin
    /// messages and commands. Driven each frame by <see cref="LocalSpeechBubbleController"/>.
    /// </summary>
    internal sealed class TypingReporter
    {
        /// <summary>No change to the text for this long reads as paused (/tg/ goes back to its "thinking" bubble after the same time).</summary>
        internal const float PauseSeconds = 5f;

        private Entity _speaker;
        private LocalSpeechEmitter _emitter;
        private TypingState _reported;
        private string _draft;
        private float _draftChangedAt;

        /// <param name="draft">The text in the compose box, or null while it is closed.</param>
        /// <param name="voiceLevel">Set while voice typing (<see cref="LocalSpeechBubbleController.VoiceLevel"/>).</param>
        internal void Update(Entity speaker, string draft, float? voiceLevel, ComposeTargets targets,
            Func<string, CommsChannel> radioWord, float now)
        {
            TypingState state = Read(draft, draft == null ? default : targets.Route(draft, radioWord), now);
            if (draft == null && voiceLevel > VoiceTypingChip.Broken)
            {
                state = StateFor(targets.Route(null, null), paused: false);
            }

            Report(speaker, state);
        }

        /// <summary>What a compose box holding <paramref name="draft"/> shows the others (null: closed).</summary>
        internal TypingState Read(string draft, ComposeRoute route, float now)
        {
            if (draft != _draft)
            {
                _draft = draft;
                _draftChangedAt = now;
            }

            // An emote is no talk: the body does it, and no line is being written.
            return draft == null || route.IsEmote || IsCommand(draft.TrimStart())
                ? TypingState.None
                : StateFor(route, now - _draftChangedAt >= PauseSeconds);
        }

        private static TypingState StateFor(ComposeRoute route, bool paused)
        {
            if (route.Ooc.HasValue)
            {
                return TypingState.None;
            }

            return route.Radio != null
                ? paused ? TypingState.RadioPaused : TypingState.RadioTyping
                : paused ? TypingState.Paused : TypingState.Typing;
        }

        /// <summary>
        /// <c>/bug</c>, or a slash word still being typed: "/oo" may become /ooc, so it shows nothing until the word ends and
        /// the line's route is known. So does a lone ":", which may become a radio key.
        /// </summary>
        private static bool IsCommand(string draft) =>
            ChatCommands.IsCommand(draft)
            || draft == ":"
            || (draft.Length > 0 && draft[0] == '/' && (draft.IndexOf(' ') < 0 || BugCommand.TryParse(draft, out _)));

        private void Report(Entity speaker, TypingState state)
        {
            // A new body starts unreported; the server clears the one left behind.
            if (speaker != _speaker)
            {
                _speaker = speaker;
                _emitter = speaker != null ? speaker.GetComponent<LocalSpeechEmitter>() : null;
                _reported = TypingState.None;
            }

            if (_emitter == null || !_emitter.IsOwner)
            {
                _reported = TypingState.None;
                return;
            }

            if (!_emitter.CanSpeak)
            {
                state = TypingState.None;
            }

            if (state != _reported)
            {
                _reported = state;
                _emitter.CmdReportTyping(state);
            }
        }
    }
}
