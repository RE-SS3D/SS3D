using System;
using System.Collections.Generic;
using System.Linq;

namespace SS3D.Systems.StationAi
{
    /// <summary>One door as the AI's line to it shows it. The game's is <see cref="StationAiAirlock"/>.</summary>
    public interface IStationAiDoor
    {
        /// <summary>The AI control wire is whole. Without it the AI neither sees nor works the door.</summary>
        bool IsLinked { get; }
        bool HasPower { get; }
        bool IsOpen { get; }
        bool IsBolted { get; }
        bool IsWelded { get; }
        /// <summary>A firelock is down across it.</summary>
        bool IsSealed { get; }
        /// <summary>The bolts can still be worked from afar.</summary>
        bool BoltsAnswer { get; }

        void Open();

        /// <summary>Raises the firelock across it for a few seconds.</summary>
        void LiftFirelock();
        void Close();
        void SetBolted(bool bolted);

        /// <summary>Writes the AI into the door's own access log, like anyone who opens it.</summary>
        void LogUse();
    }

    /// <summary>A door the AI knows of, under the name it has all round.</summary>
    public sealed class StationAiKnownDoor
    {
        public StationAiKnownDoor(string name, string openedBy, bool isOffLimits, IStationAiDoor door, string room = null, string other = null)
        {
            Room = room;
            Other = other;
            Name = name;
            OpenedBy = openedBy;
            IsOffLimits = isOffLimits;
            Door = door;
        }

        public string Name { get; }

        /// <summary>"everyone", or the jobs whose card opens it.</summary>
        public string OpenedBy { get; }

        public bool IsOffLimits { get; }

        /// <summary>The rooms it joins; the second is null for outside.</summary>
        public string Room { get; }
        public string Other { get; }
        public IStationAiDoor Door { get; }
    }

    /// <summary>The station's doors: the AI opens, closes, bolts and unbolts them, and hears when it loses one.</summary>
    public sealed class StationAiDoors : IStationSense, IStationAction
    {
        private readonly IReadOnlyList<StationAiKnownDoor> _doors;
        private readonly HashSet<StationAiKnownDoor> _bolted = new();
        private readonly HashSet<StationAiKnownDoor> _lost = new();

        public StationAiDoors(IReadOnlyList<StationAiKnownDoor> doors)
        {
            _doors = doors;
        }

        public IReadOnlyList<StationAiKnownDoor> All => _doors;

        public IEnumerable<string> Standing
        {
            get
            {
                Forget();
                List<string> known = new();
                List<string> cut = new();
                List<string> dark = new();
                foreach (StationAiKnownDoor door in _doors)
                {
                    if (!door.Door.IsLinked) cut.Add(door.Name);
                    else if (!door.Door.HasPower) dark.Add(door.Name);
                    else if (StateOf(door) is { } state) known.Add($"{door.Name} ({state})");
                }

                // Any other door is shut and not bolted, the brief says, so one it can't read has to be named.
                yield return known.Count > 0 ? $"Doors open or bolted now: {StationAiText.Some(known)}."
                    : cut.Count + dark.Count > 0 ? "Doors open or bolted now: none that you know of." : "Doors open or bolted now: none.";
                if (cut.Count > 0) yield return $"Doors you have no control of, so their state is unknown: {StationAiText.Some(cut)}.";
                if (dark.Count > 0) yield return $"Doors without power, so their state is unknown: {StationAiText.Some(dark)}.";
            }
        }

        public string About(string room)
        {
            Forget();
            List<string> here = _doors.Where(door => door.Room == room || door.Other == room).Select(door => door.Name + " ("
                + (!door.Door.IsLinked ? "you have no control of it" : !door.Door.HasPower ? "no power" : StateOf(door) ?? "shut")
                + (door.Door.IsSealed ? ", a firelock is down across it" : "") + ")").ToList();
            return here.Count == 0 ? null : $"Doors: {string.Join("; ", here)}.";
        }

        public IEnumerable<StationAiReport> Sense(double now)
        {
            Forget();
            foreach (StationAiKnownDoor door in _doors)
            {
                if (door.IsOffLimits) continue;
                if (!door.Door.IsLinked && _lost.Add(door))
                    yield return new StationAiReport($"You no longer have control of {door.Name}. Its state is unknown.", false);
                else if (door.Door.IsLinked && _lost.Remove(door))
                    yield return new StationAiReport($"You have control of {door.Name} again.", false);
            }
        }

        public StationAiDeed Do(string target, string deed)
        {
            StationAiKnownDoor known = Find(target);
            if (known == null) return new StationAiDeed(false, $"Nothing happened: there is no door called {StationAiText.Quote(target, 80)}.");
            string verb = deed?.Trim().ToLowerInvariant();
            if (verb is not ("open" or "close" or "bolt" or "unbolt"))
                return new StationAiDeed(false, $"Nothing happened to {known.Name}: you can open, close, bolt or unbolt a door.");

            bool wasSealed = known.Door.IsSealed;
            string problem = known.IsOffLimits ? "it is off limits to you"
                : !known.Door.IsLinked ? "you have no control of it"
                : !known.Door.HasPower ? "it has no power"
                : verb switch
                {
                    "open" => Open(known.Door),
                    "close" => Close(known.Door),
                    "bolt" => Bolt(known),
                    _ => Unbolt(known),
                };
            if (problem != null) return new StationAiDeed(false, $"You could not {verb} {known.Name}: {problem}.");
            known.Door.LogUse();
            string done = verb switch { "open" => "opened", "close" => "closed", "bolt" => "closed and bolted", _ => "unbolted" };
            return new StationAiDeed(true, $"You {done} {known.Name}."
                + (verb == "open" && wasSealed ? " You lifted the firelock across it; it drops again in a few seconds while there is danger." : ""));
        }

        public string LetGo()
        {
            Forget();
            List<StationAiKnownDoor> lifted = _bolted.Where(door => door.Door.BoltsAnswer).ToList();
            foreach (StationAiKnownDoor door in lifted) door.Door.SetBolted(false);
            _bolted.Clear();
            return lifted.Count == 0 ? null : Listed("Your bolts were lifted", lifted);
        }

        /// <summary>Null for a door that is shut and not bolted.</summary>
        private string StateOf(StationAiKnownDoor door)
        {
            string open = door.Door.IsOpen ? "open" : null;
            if (!door.Door.IsBolted) return open;
            return (open == null ? "bolted" : "open and bolted,") + (_bolted.Contains(door) ? " by you" : open == null ? ", not by you" : " not by you");
        }

        private static string Open(IStationAiDoor door)
        {
            if (door.IsOpen) return null;
            if (door.IsBolted) return "it is bolted";
            if (door.IsWelded) return "it is welded shut";
            if (door.IsSealed) door.LiftFirelock();
            if (door.IsSealed) return "the firelock across it did not lift";
            door.Open();
            return door.IsOpen ? null : "it did not move";
        }

        private static string Close(IStationAiDoor door)
        {
            if (!door.IsOpen) return null;
            if (door.IsBolted) return "it is bolted open";
            door.Close();
            return door.IsOpen ? "something is in the doorway; it will close when that moves" : null;
        }

        private string Bolt(StationAiKnownDoor known)
        {
            // Bolts that are down already, whoever dropped them, are not the AI's to lift later.
            if (known.Door.IsBolted) return known.Door.IsOpen ? "it is bolted open" : null;
            if (!known.Door.BoltsAnswer) return "its bolts do not answer";
            if (Close(known.Door) is { } problem) return problem;
            known.Door.SetBolted(true);
            _bolted.Add(known);
            return null;
        }

        private string Unbolt(StationAiKnownDoor known)
        {
            if (!known.Door.IsBolted) return null;
            if (!known.Door.BoltsAnswer) return "its bolts do not answer";
            known.Door.SetBolted(false);
            _bolted.Remove(known);
            return null;
        }

        /// <summary>Someone else raised bolts it had dropped.</summary>
        private void Forget() => _bolted.RemoveWhere(door => !door.Door.IsBolted);

        private StationAiKnownDoor Find(string name)
        {
            string wanted = StationAiText.OneLine(name, 200);
            return _doors.FirstOrDefault(door => string.Equals(door.Name, wanted, StringComparison.OrdinalIgnoreCase));
        }

        private static string Listed(string what, IEnumerable<StationAiKnownDoor> doors)
        {
            string names = string.Join("; ", doors.Select(door => door.Name));
            return names.Length == 0 ? null : $"{what}: {names}.";
        }
    }
}
