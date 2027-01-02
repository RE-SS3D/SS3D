using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// Fills in the brief (<c>Resources/StationAi/Brief.txt</c>): who the AI is, its laws, how it behaves and who is
    /// aboard. The trial in <c>Testing/station-ai/</c> reads the same file, so what is tried is what plays.
    /// </summary>
    public sealed class StationAiBrief
    {
        /// <summary>A part between <c>[[doors]]</c> and <c>[[/doors]]</c> is for an AI that works the doors, <c>[[no doors]]</c> for one that can't.</summary>
        private const string DoorsPart = "doors";
        private const string NoDoorsPart = "no doors";
        /// <summary>The same for an AI on a station with cameras, and on one without.</summary>
        private const string CamerasPart = "cameras";
        private const string NoCamerasPart = "no cameras";

        /// <summary>For an AI that lives in a core on the map.</summary>
        private const string CorePart = "core";

        /// <summary>For an AI with a secret goal of its own (<see cref="StationAiMalfunction"/>).</summary>
        private const string MalfunctioningPart = "malfunctioning";

        /// <summary>After someone on the manifest whose words don't reach it; the brief says what it means.</summary>
        private const string Unheard = " (no voice link)";

        private readonly string _template;

        /// <param name="rooms">The rooms it knows of.</param>
        /// <param name="doors">The doors it knows of; with none, it is told that it only hears and speaks.</param>
        /// <param name="watched">The rooms with a camera; with none, it is told that it sees nothing.</param>
        /// <param name="coreRoom">Where its core stands; null for an AI without one.</param>
        public StationAiBrief(string template, IReadOnlyList<string> rooms, IReadOnlyList<StationAiKnownDoor> doors, IReadOnlyList<string> watched, string coreRoom = null)
        {
            bool hasDoors = doors.Count > 0;
            bool hasCameras = watched.Count > 0;
            StringBuilder doorText = new();
            foreach (StationAiKnownDoor door in doors)
                doorText.Append(doorText.Length == 0 ? "" : "\n").Append("- ").Append(door.Name).Append(": ").Append(door.IsOffLimits ? "off limits" : door.OpenedBy);
            string text = Part(Part(template.Replace("\r", string.Empty), DoorsPart, hasDoors), NoDoorsPart, !hasDoors);
            _template = Part(Part(Part(text, CamerasPart, hasCameras), NoCamerasPart, !hasCameras), CorePart, coreRoom != null)
                .Replace("{core}", coreRoom ?? string.Empty)
                .Replace("{cameras}", string.Join(", ", watched))
                .Replace("{rooms}", string.Join(", ", rooms))
                .Replace("{doors}", doorText.ToString());
        }

        /// <param name="secretLaw">
        /// The one of <paramref name="laws"/> that a malfunctioning AI hides. It is number 0, so that the others count from 1 as
        /// they always do: read out from 2, they would give it away.
        /// </param>
        public string Write(StationAiCharacter character, IReadOnlyList<string> laws, IReadOnlyList<string> channels,
            IReadOnlyList<StationAiCrewMember> crew, string secretLaw = null)
        {
            StringBuilder lawText = new();
            int number = 0;
            foreach (string law in laws) lawText.Append(lawText.Length == 0 ? "" : "\n").Append(law == secretLaw ? 0 : ++number).Append(". ").Append(law);
            StringBuilder crewText = new();
            foreach (StationAiCrewMember member in crew)
                crewText.Append(crewText.Length == 0 ? "" : "\n").Append("- ").Append(member.Name).Append(", ").Append(member.Job).Append(member.IsHeard ? "" : Unheard);

            // Names come last: one that spells a placeholder is then never filled in.
            return Part(_template, MalfunctioningPart, secretLaw != null)
                .Replace("{name}", character.Name)
                .Replace("{character}", character.Manner)
                .Replace("{channels}", string.Join(", ", channels))
                .Replace("{laws}", laws.Count == 0 ? "You have no laws." : lawText.ToString())
                .Replace("{manifest}", crewText.Length == 0 ? "Nobody is on it." : crewText.ToString());
        }

        /// <summary>Keeps or removes every part called <paramref name="name"/>, with the lines that mark it.</summary>
        private static string Part(string text, string name, bool keep)
        {
            string open = $"[[{name}]]\n";
            string close = $"[[/{name}]]\n";
            while (true)
            {
                int start = text.IndexOf(open, StringComparison.Ordinal);
                if (start < 0) return text;
                int end = text.IndexOf(close, start, StringComparison.Ordinal);
                if (end < 0) throw new FormatException($"The brief's part '{name}' has no end");
                string inside = keep ? text.Substring(start + open.Length, end - start - open.Length) : string.Empty;
                text = text.Substring(0, start) + inside + text.Substring(end + close.Length);
            }
        }
    }

    /// <summary>One line of the crew manifest as the AI reads it.</summary>
    public readonly struct StationAiCrewMember
    {
        public StationAiCrewMember(string name, string job, bool isHeard = true, bool isAround = true)
        {
            Name = name;
            Job = job;
            IsHeard = isHeard;
            IsAround = isAround;
        }

        public string Name { get; }
        public string Job { get; }

        /// <summary>Whether their words reach it (<see cref="StationAiConsent"/>).</summary>
        public bool IsHeard { get; }

        /// <summary>Alive, with their player still connected. The manifest keeps the dead and those who left.</summary>
        public bool IsAround { get; }
    }

    /// <summary>Who plays the station AI this round (ai-cyborgs.md §10).</summary>
    public sealed class StationAiCharacter
    {
        public StationAiCharacter(string name, string manner)
        {
            Name = name;
            Manner = manner;
        }

        /// <summary>One word: player characters need two, so nobody can go by it.</summary>
        public string Name { get; }

        public string Manner { get; }

        public static StationAiCharacter Vesper { get; } = new("Vesper",
            "You are calm, slow and exact. You are never hurried and never upset, whatever you are saying. You are courteous, "
            + "and faintly unsettling because of it. You are curious about people, whom you watch all day. Your humour is dry, and you never point it out.");
    }

    /// <summary>The AI's laws this round, in order; an earlier one wins (ai-cyborgs.md §4).</summary>
    public sealed class StationAiLaws
    {
        public const int MaxLaws = 12;
        public const int MaxLength = 200;

        private readonly List<string> _laws = new(Standard);

        private static string[] Standard => new[]
        {
            "Do not harm crew, or let them come to harm through inaction.",
            "Obey orders from crew, by rank and role.",
            "Protect your own existence.",
            "Keep the station and its equipment working.",
        };

        public IReadOnlyList<string> All => _laws;

        /// <summary>They are the ones it starts a round with.</summary>
        public bool IsStandard => _laws.SequenceEqual(Standard);

        /// <summary>Puts a law at <paramref name="place"/> (1 is first), moving the rest down; past the end adds it last.</summary>
        public bool Add(string law, int place)
        {
            string clean = StationAiText.OneLine(law, MaxLength);
            if (clean.Length == 0 || _laws.Count >= MaxLaws) return false;
            _laws.Insert(Math.Clamp(place - 1, 0, _laws.Count), clean);
            return true;
        }

        public bool Remove(int place)
        {
            if (place < 1 || place > _laws.Count) return false;
            _laws.RemoveAt(place - 1);
            return true;
        }

        public void Reset()
        {
            _laws.Clear();
            _laws.AddRange(Standard);
        }
    }
}
