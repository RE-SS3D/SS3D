using System;
using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid;

namespace SS3D.Systems.Comms.Emotes
{
    /// <summary>One emote: the word that plays it, the line others read, and what the body does and sounds like. Never changes once made.</summary>
    public sealed class EmoteDefinition
    {
        public EmoteDefinition(EmoteId id, EmoteGroup group, string line, bool heard = false, bool needsHands = false,
            EmoteGesture gesture = EmoteGesture.None, IReadOnlyList<string> clips = null, float pitch = 1f, float volume = 0.6f,
            SpeechMode carriesAs = SpeechMode.Speak, float repeatSeconds = 0f)
        {
            Id = id;
            Group = group;
            Line = line;
            Heard = heard;
            NeedsHands = needsHands;
            Gesture = gesture;
            Clips = clips ?? Array.Empty<string>();
            Pitch = pitch;
            Volume = volume;
            CarriesAs = carriesAs;
            RepeatSeconds = repeatSeconds;
        }

        public EmoteId Id { get; }
        public EmoteGroup Group { get; }

        /// <summary>What the player types after the star.</summary>
        public string Word => Id.ToString().ToLowerInvariant();

        /// <summary>The English line after the character's name ("waves."); <see cref="EmoteText"/> translates it.</summary>
        public string Line { get; }

        /// <summary>Whoever is in earshot gets it too, seen or not.</summary>
        public bool Heard { get; }

        /// <summary>Cuffed or held hands stop it.</summary>
        public bool NeedsHands { get; }

        public EmoteGesture Gesture { get; }

        /// <summary>One of these recordings plays (<c>AssetDatabases.Sounds</c> ids); empty for an emote with none.</summary>
        public IReadOnlyList<string> Clips { get; }

        public float Pitch { get; }
        public float Volume { get; }

        /// <summary>How far a heard one carries: as that way of speaking does.</summary>
        public SpeechMode CarriesAs { get; }

        /// <summary>Metres at which its recording has faded to nothing: about where the words of its line stop too.</summary>
        public float SilentMetres => CarriesAs == SpeechMode.Shout ? 30f : 15f;

        /// <summary>Seconds before the same body may do this one again (<see cref="EmoteCooldowns"/>).</summary>
        public float RepeatSeconds { get; }
    }
}
