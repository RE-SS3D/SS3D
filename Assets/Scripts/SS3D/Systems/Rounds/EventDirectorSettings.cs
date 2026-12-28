using System;
using System.Collections.Generic;

namespace SS3D.Systems.Rounds
{
    /// <summary>Whether the event director runs (<c>event-director.md</c> §6, §7). Append new values: these enums cross the wire and are saved as numbers.</summary>
    public enum DirectorMode : byte
    {
        On,

        /// <summary>It decides and logs, and starts nothing.</summary>
        Shadow,

        Off,
    }

    /// <summary>The director's temperament (<c>event-director.md</c> §6).</summary>
    public enum Storyteller : byte
    {
        CentralCommand,
        Ian,
        Honkmother,

        /// <summary>One of the others, drawn anew each round; players are told only that it is random.</summary>
        Random,
    }

    public enum EventFrequency : byte
    {
        Rare,
        Normal,
        Frequent,
    }

    public enum StationEventSize : byte
    {
        Small,
        Medium,
        Large,
    }

    /// <summary>The server's station event settings. A server rule: it applies at once, in any round state.</summary>
    [Serializable]
    public struct EventDirectorSettings
    {
        /// <summary>More than there are events, and room for an old server's names.</summary>
        public const int MaxDisabled = 64;

        public const int MaxIdLength = 48;

        public DirectorMode Mode;
        public Storyteller Storyteller;
        public EventFrequency Frequency;

        /// <summary>No event larger than this.</summary>
        public StationEventSize LargestSize;

        /// <summary>Ids of the events switched off; null for none.</summary>
        public string[] Disabled;

        /// <summary>Shadow until the events can act (2026-12_event-director.md, Phase 1); then on (owner, 2026-12-28).</summary>
        public static EventDirectorSettings Default => new()
        {
            Mode = DirectorMode.Shadow,
            Storyteller = Storyteller.CentralCommand,
            Frequency = EventFrequency.Normal,
            LargestSize = StationEventSize.Large,
            Disabled = Array.Empty<string>(),
        };

        /// <summary>What players may know: the storyteller's name while events can happen, else empty.</summary>
        public readonly string PublicStoryteller => Mode == DirectorMode.On ? StorytellerText.NameOf(Storyteller) : string.Empty;

        public readonly bool IsDisabled(string id) => Disabled != null && Array.IndexOf(Disabled, id) >= 0;

        public readonly EventDirectorSettings With(string id, bool enabled)
        {
            EventDirectorSettings result = this;
            List<string> disabled = new(Disabled ?? Array.Empty<string>());
            disabled.Remove(id);
            if (!enabled)
            {
                disabled.Add(id);
            }

            result.Disabled = disabled.ToArray();
            return result;
        }

        /// <summary>These settings with every value a client or an old file got wrong put back to its default.</summary>
        public readonly EventDirectorSettings Sanitized()
        {
            EventDirectorSettings result = Default;
            if (Enum.IsDefined(typeof(DirectorMode), Mode))
            {
                result.Mode = Mode;
            }

            if (Enum.IsDefined(typeof(Storyteller), Storyteller))
            {
                result.Storyteller = Storyteller;
            }

            if (Enum.IsDefined(typeof(EventFrequency), Frequency))
            {
                result.Frequency = Frequency;
            }

            if (Enum.IsDefined(typeof(StationEventSize), LargestSize))
            {
                result.LargestSize = LargestSize;
            }

            List<string> disabled = new();
            foreach (string id in Disabled ?? Array.Empty<string>())
            {
                if (disabled.Count < MaxDisabled && !string.IsNullOrWhiteSpace(id) && id.Length <= MaxIdLength && !disabled.Contains(id))
                {
                    disabled.Add(id);
                }
            }

            result.Disabled = disabled.ToArray();
            return result;
        }
    }

    /// <summary>What a storyteller is called, and the line or two an admin reads when choosing one.</summary>
    public static class StorytellerText
    {
        public static string NameOf(Storyteller storyteller) => storyteller switch
        {
            Storyteller.Ian => "Ian",
            Storyteller.Honkmother => "The Honkmother",
            Storyteller.Random => "Random",
            _ => "Central Command",
        };

        public static string Explain(Storyteller storyteller) => storyteller switch
        {
            Storyteller.Ian => "A quiet shift. Fewer events, longer rests and nothing large.",
            Storyteller.Honkmother => "Anything, at any time. No build-up and no rest, and it only lets up when the station is falling apart.",
            Storyteller.Random => "One of the three, drawn anew each round. Players only see “Random”.",
            _ => "Trouble comes in waves that slowly grow, with time to recover in between. It holds back while the crew is losing.",
        };

        public static string Explain(DirectorMode mode) => mode switch
        {
            DirectorMode.On => "Events happen on the station.",
            DirectorMode.Shadow => "It chooses events and writes them to the server log, but nothing happens on the station.",
            _ => "No station events.",
        };
    }
}
