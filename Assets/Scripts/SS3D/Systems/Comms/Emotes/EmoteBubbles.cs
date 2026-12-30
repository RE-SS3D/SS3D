using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Examine;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Vision;

namespace SS3D.Systems.Comms.Emotes
{
    /// <summary>
    /// Client: turns an emote that arrived into a line over its body, for what the local viewer sees and hears
    /// (<see cref="EmotePerception"/>). Owned by <see cref="LocalSpeechBubbleController"/>, which stacks and draws it like speech.
    /// </summary>
    internal sealed class EmoteBubbles
    {
        private readonly LocalSpeechConfig _config;
        private readonly LocalSpeechListener _listener;
        private VisionSubSystem _vision;

        internal EmoteBubbles(LocalSpeechConfig config, LocalSpeechListener listener)
        {
            _config = config;
            _listener = listener;
        }

        /// <summary>The line <paramref name="viewer"/> gets, or false for one they neither see nor hear.</summary>
        internal bool TryRead(Entity viewer, Entity actor, EmoteDefinition emote, EmoteHow how, float now, out ActiveSpeech line)
        {
            line = default;
            bool inReach = _listener.TryMeasure(viewer, actor, _config.MaxReach, out float distance, out bool blocked);
            bool voiced = (how & EmoteHow.Voiced) != 0;
            EmoteNotice notice = Judge(viewer, actor, emote, voiced, inReach, distance, blocked);
            if (notice == EmoteNotice.Nothing)
            {
                return false;
            }

            string text = EmoteText.Line(emote);
            line = new ActiveSpeech
            {
                Text = text,
                Mode = SpeechMode.Emote,
                StartTime = now,
                ExpiryTime = now + _config.GetFadeDuration(text.Length),
                CurrentTier = AudibilityTier.Inaudible,
                HeardTier = AudibilityTier.Clear,
                Emote = emote,
                IsVoiced = voiced,
                Name = notice == EmoteNotice.Unnamed ? EmoteText.Someone() : NameOf(actor),
                IsUnnamed = notice == EmoteNotice.Unnamed,
            };
            return true;
        }

        /// <summary>Whether a line on screen still shows: it goes once its body is neither seen nor heard, and is never garbled.</summary>
        internal AudibilityTier TierOf(ActiveSpeech line, Entity viewer, Entity actor, bool inReach, float distance, bool blocked) =>
            Judge(viewer, actor, line.Emote, line.IsVoiced, inReach, distance, blocked) == EmoteNotice.Nothing
                ? AudibilityTier.Inaudible
                : AudibilityTier.Clear;

        private EmoteNotice Judge(Entity viewer, Entity actor, EmoteDefinition emote, bool voiced, bool inReach, float distance, bool blocked)
        {
            if (_vision == null)
            {
                SubSystems.TryGet(out _vision);
            }

            AudibilityTier cap = LocalSpeechListener.HearingCapOf(viewer);
            AudibilityTier heard = voiced && inReach
                ? LocalSpeechListener.Settle(LocalSpeechListener.Classify(distance, blocked, _config.RangeOf(emote.CarriesAs)), cap)
                : AudibilityTier.Inaudible;
            // The reach of the typing dots, which are seen too (comms.md §5).
            bool isSeen = inReach && distance <= _config.Speak.Reach && (_vision == null || _vision.IsShown(actor));
            bool isAware = viewer == null || !viewer.TryGetComponent(out HumanHealthController health) || EmotePerception.IsAware(health.Snapshot);
            return EmotePerception.Judge(viewer == actor, isAware, isSeen, heard);
        }

        /// <summary>The name they present, as examine and action lines give it.</summary>
        private static string NameOf(Entity actor) => actor.TryGetComponent(out HumanInventory inventory)
            ? PresentedIdentity.DisplayName(inventory)
            : LocalSpeechChipText.ResolveSpeakerName(actor);
    }
}
