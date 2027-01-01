using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SS3D.Systems.StationAi
{
    /// <summary>One camera, by the room it hangs in.</summary>
    public readonly struct StationAiCameraReading
    {
        public StationAiCameraReading(string room, bool isIntact, bool isWorking)
        {
            Room = room;
            IsIntact = isIntact;
            IsWorking = isWorking;
        }

        public string Room { get; }

        /// <summary>Nobody has cut or smashed it.</summary>
        public bool IsIntact { get; }

        /// <summary>Intact, and it has power.</summary>
        public bool IsWorking { get; }
    }

    /// <summary>Someone a working camera sees now, as a person looking from the camera would describe them.</summary>
    public readonly struct StationAiSighting
    {
        public StationAiSighting(string account, string name, string room, string door, string looks, bool canTalk = true)
        {
            Account = account;
            Name = name;
            Room = room;
            Door = door;
            Looks = looks;
            CanTalk = canTalk;
        }

        /// <summary>Finds a speaker's own body. Never logged or sent; null for a body nobody plays.</summary>
        public string Account { get; }

        /// <summary>Who their face and ID say they are, or what they wear.</summary>
        public string Name { get; }

        public string Room { get; }

        /// <summary>The door they stand by; null for none.</summary>
        public string Door { get; }

        /// <summary>What else shows: "is handcuffed; holds a crowbar". Empty for nothing of note.</summary>
        public string Looks { get; }

        /// <summary>Awake, with a player at the keys.</summary>
        public bool CanTalk { get; }

        /// <summary>"by Hallway to Medbay, holds a crowbar", or empty.</summary>
        public string Details => string.Join(", ", new[] { Door == null ? "" : "by " + Door, Looks }.Where(part => !string.IsNullOrEmpty(part)));
    }

    /// <summary>What the cameras give the AI. The game's is <see cref="StationAiEyes"/>.</summary>
    public interface IStationAiEyes
    {
        /// <summary>Every camera in a room it knows.</summary>
        IEnumerable<StationAiCameraReading> Cameras { get; }

        /// <summary>Everyone a working camera sees now.</summary>
        IEnumerable<StationAiSighting> Seen { get; }
    }

    /// <summary>
    /// The AI's sight (ai-cyborgs.md §3): who a camera sees, in words, and only when it looks. What no camera sees is said to
    /// be unseen, never absent. It hears when someone puts a camera out, not who did.
    /// </summary>
    public sealed class StationAiCameras : IStationSense
    {
        private const int MaxNamed = 12;

        private readonly IStationAiEyes _eyes;
        private readonly IReadOnlyList<string> _rooms;
        private readonly Dictionary<string, News> _news = new();

        /// <param name="rooms">Every room the AI knows of.</param>
        public StationAiCameras(IStationAiEyes eyes, IReadOnlyList<string> rooms)
        {
            _eyes = eyes;
            _rooms = rooms;
            Rooms = eyes.Cameras.Select(camera => camera.Room).Distinct().OrderBy(room => room, StringComparer.Ordinal).ToList();
        }

        /// <summary>The rooms that had a camera when the round began.</summary>
        public IReadOnlyList<string> Rooms { get; }

        public IEnumerable<string> Standing
        {
            get
            {
                if (Rooms.Count == 0) yield break;
                string blind = string.Join(", ", _eyes.Cameras.GroupBy(camera => camera.Room).Where(room => !room.Any(camera => camera.IsWorking))
                    .Select(room => room.Key).OrderBy(room => room, StringComparer.Ordinal));
                if (blind.Length > 0) yield return $"Rooms whose cameras are all out: {blind}.";
            }
        }

        public IEnumerable<StationAiReport> Sense(double now)
        {
            foreach (IGrouping<string, StationAiCameraReading> room in _eyes.Cameras.GroupBy(camera => camera.Room))
            {
                int intact = room.Count(camera => camera.IsIntact);
                if (!_news.TryGetValue(room.Key, out News news))
                {
                    _news[room.Key] = new News { Intact = intact };
                    continue;
                }

                // Someone who cuts and mends it over and over is told of now and then.
                if (news.Intact == intact || now - news.Told < StationAiAlarms.RoomSeconds) continue;
                string left = intact == 0 ? "None works there now." : $"{intact} of {room.Count()} there are whole.";
                string text = intact < news.Intact ? $"A camera in {room.Key} went dead. {left}" : $"A camera in {room.Key} is back. {left}";
                news.Intact = intact;
                news.Told = now;
                yield return new StationAiReport(text, false);
            }
        }

        /// <summary>Where a speaker is, for their line in the log: "seen in Hallway, by Hallway to Medbay". Null without cameras.</summary>
        public string Whereabouts(string account, string voice)
        {
            if (Rooms.Count == 0) return null;
            foreach (StationAiSighting seen in _eyes.Seen)
            {
                if (seen.Account == null || !string.Equals(seen.Account, account, StringComparison.OrdinalIgnoreCase)) continue;
                string shown = string.Equals(seen.Name, voice, StringComparison.OrdinalIgnoreCase) ? "" : $" as {StationAiText.Quote(seen.Name, 140)}";
                return $"seen in {seen.Room}{shown}" + (seen.Details.Length == 0 ? "" : ", " + seen.Details);
            }

            return "not seen by any camera";
        }

        /// <summary>What the cameras show of a room, or of a person by the name they go by.</summary>
        public string Look(string target)
        {
            return RoomNamed(target) is { } room ? LookInto(room) : LookFor(StationAiText.OneLine(target, 80));
        }

        /// <summary>Whether a camera sees someone who goes by this name now.</summary>
        public bool Sees(string name) => _eyes.Seen.Any(person => person.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>The room it means, as the brief names it; null for anything else.</summary>
        public string RoomNamed(string target)
        {
            string wanted = StationAiText.OneLine(target, 80);
            return _rooms.FirstOrDefault(known => string.Equals(known, wanted, StringComparison.OrdinalIgnoreCase));
        }

        private string LookInto(string room)
        {
            List<StationAiCameraReading> cameras = _eyes.Cameras.Where(camera => camera.Room == room).ToList();
            List<StationAiSighting> seen = _eyes.Seen.Where(person => person.Room == room).ToList();
            bool isWatched = cameras.Any(camera => camera.IsWorking);
            StringBuilder text = new(room);
            text.Append(cameras.Count == 0 ? " has no camera." : isWatched ? "." : ": its cameras are out.");
            if (seen.Count == 0)
                return text.Append(isWatched ? " You see nobody there, but a camera doesn't cover every corner." : " You cannot see who is there.").ToString();
            // A camera across the way may see in.
            text.Append(" You see: ").Append(string.Join("; ", seen.Take(MaxNamed).Select(Described)));
            if (seen.Count > MaxNamed) text.Append($"; and {seen.Count - MaxNamed} more");
            return text.Append('.').ToString();
        }

        private string LookFor(string name)
        {
            List<string> found = _eyes.Seen.Where(person => person.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 && name.Length > 2)
                .Take(MaxNamed).Select(person => $"{Described(person)}, in {person.Room}").ToList();
            return found.Count == 0
                ? $"No camera sees {StationAiText.Quote(name, 80)} now. They may be anywhere the cameras don't cover."
                : $"You see: {string.Join("; ", found)}.";
        }

        /// <summary>Told only who is by a door, the model put the others there too, so it is told both.</summary>
        private static string Described(StationAiSighting person) =>
            $"{person.Name} ({(person.Door == null ? "away from the doors" : "by " + person.Door)}{(person.Looks.Length == 0 ? "" : ", " + person.Looks)})";

        private sealed class News
        {
            public int Intact;
            public double Told = double.NegativeInfinity;
        }
    }
}
