using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.StationAi
{
    /// <summary>What the model decided, as it wrote it. <see cref="StationAiMind"/> checks it before anything happens.</summary>
    public sealed class StationAiAnswer
    {
        private StationAiAnswer(string why, List<StationAiLine> lines, List<StationAiDoorOrder> doors, List<string> looks)
        {
            Why = why;
            Lines = lines;
            Doors = doors;
            Looks = looks;
        }

        /// <summary>Its reason, for admins; never shown to the crew.</summary>
        public string Why { get; }

        public IReadOnlyList<StationAiLine> Lines { get; }

        /// <summary>Doors to work, in this order.</summary>
        public IReadOnlyList<StationAiDoorOrder> Doors { get; }

        /// <summary>Rooms and people it wants to see on the cameras before it decides.</summary>
        public IReadOnlyList<string> Looks { get; }

        /// <summary>False when the text isn't the JSON object that was asked for.</summary>
        public static bool TryParse(string text, out StationAiAnswer answer)
        {
            answer = null;
            if (!TryReadObject(text, out Written written)) return false;
            List<StationAiLine> lines = new();
            foreach (WrittenLine line in written.say ?? Array.Empty<WrittenLine>())
            {
                string said = StationAiText.OneLine(line?.text, int.MaxValue);
                if (said.Length > 0) lines.Add(new StationAiLine(line.channel?.Trim() ?? string.Empty, said));
            }

            List<StationAiDoorOrder> doors = new();
            foreach (WrittenDoor door in written.doors ?? Array.Empty<WrittenDoor>())
                if (!string.IsNullOrWhiteSpace(door?.door)) doors.Add(new StationAiDoorOrder(door.door, door.@do));
            List<string> looks = new();
            foreach (string look in written.look ?? Array.Empty<string>())
                if (!string.IsNullOrWhiteSpace(look)) looks.Add(look);
            answer = new StationAiAnswer(StationAiText.OneLine(written.why, 400), lines, doors, looks);
            return true;
        }

        /// <summary>The summary the model wrote of the log's oldest part; null when it isn't one.</summary>
        public static string ReadSummary(string text, int maxLength)
        {
            if (!TryReadObject(text, out Written written) || string.IsNullOrWhiteSpace(written.summary)) return null;
            return StationAiText.OneLine(written.summary, maxLength);
        }

        private static bool TryReadObject(string text, out Written written)
        {
            written = null;
            // Some models fence their JSON whatever they are told.
            int start = text?.IndexOf('{') ?? -1;
            int end = text?.LastIndexOf('}') ?? -1;
            if (start < 0 || end < start) return false;
            try
            {
                written = JsonUtility.FromJson<Written>(text.Substring(start, end - start + 1));
            }
            catch (ArgumentException)
            {
                return false;
            }

            return written != null;
        }

        // The field names are the brief's (Resources/StationAi/Brief.txt).
        [Serializable]
        private sealed class Written
        {
            public string why;
            public WrittenLine[] say;
            public WrittenDoor[] doors;
            public string[] look;
            public string summary;
        }

        [Serializable]
        private sealed class WrittenLine
        {
            public string channel;
            public string text;
        }

        [Serializable]
        private sealed class WrittenDoor
        {
            public string door;
            public string @do;
        }
    }

    /// <summary>One door and what to do with it, both as the model wrote them.</summary>
    public readonly struct StationAiDoorOrder
    {
        public StationAiDoorOrder(string door, string deed)
        {
            Door = door;
            Deed = deed;
        }

        public string Door { get; }
        public string Deed { get; }
    }

    /// <summary>One line on one channel, named as the model knows it ("General").</summary>
    public readonly struct StationAiLine
    {
        public StationAiLine(string channel, string text)
        {
            Channel = channel;
            Text = text;
        }

        public string Channel { get; }
        public string Text { get; }
    }
}
