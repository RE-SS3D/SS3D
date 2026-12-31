using System;
using System.Collections.Generic;
using System.Linq;

namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// Names the station's doors by the rooms they join, "Hallway to Medbay", as people do; doors that would share a name
    /// also get the side they are on (station-ai effort, Decision 7).
    /// </summary>
    public static class StationAiDoorNames
    {
        public const string Outside = "outside";

        /// <summary>One name per door, in the same order, all different.</summary>
        public static string[] For(IReadOnlyList<StationAiDoorPlace> doors)
        {
            Dictionary<string, int> doorsOf = new();
            foreach (StationAiDoorPlace door in doors)
            {
                foreach (string room in new HashSet<string> { door.Room, door.Other })
                    if (room != null) doorsOf[room] = doorsOf.GetValueOrDefault(room) + 1;
            }

            string[] names = doors.Select(door => Joined(door, doorsOf)).ToArray();
            foreach (IGrouping<string, int> same in Enumerable.Range(0, names.Length).GroupBy(i => names[i]).Where(group => group.Count() > 1).ToList())
                TellApart(same.ToList(), doors, names);
            return names;
        }

        private static string Joined(StationAiDoorPlace door, Dictionary<string, int> doorsOf)
        {
            if (door.Room == door.Other) return $"{door.Room} inner door";
            if (door.Other == null) return $"{door.Room} to {Outside}";
            // The room with more doors is where people come from.
            int more = doorsOf[door.Room].CompareTo(doorsOf[door.Other]);
            bool roomFirst = more != 0 ? more > 0 : string.CompareOrdinal(door.Room, door.Other) < 0;
            return roomFirst ? $"{door.Room} to {door.Other}" : $"{door.Other} to {door.Room}";
        }

        private static void TellApart(List<int> same, IReadOnlyList<StationAiDoorPlace> doors, string[] names)
        {
            float width = same.Max(i => doors[i].X) - same.Min(i => doors[i].X);
            float height = same.Max(i => doors[i].Y) - same.Min(i => doors[i].Y);
            bool isWide = width >= height;
            List<int> ordered = isWide
                ? same.OrderBy(i => doors[i].X).ThenBy(i => doors[i].Y).ToList()
                : same.OrderByDescending(i => doors[i].Y).ThenBy(i => doors[i].X).ToList();
            string first = isWide ? "west" : "north";
            string last = isWide ? "east" : "south";
            for (int i = 0; i < ordered.Count; i++)
            {
                string side = i == 0 ? first
                    : i == ordered.Count - 1 ? last
                    : ordered.Count == 3 ? "middle"
                    : $"number {i + 1} from the {first}";
                names[ordered[i]] += ", " + side;
            }
        }
    }

    /// <summary>Where a door is: the rooms on its two sides, the second null when that side is no room.</summary>
    public readonly struct StationAiDoorPlace
    {
        public StationAiDoorPlace(string room, string other, float x, float y)
        {
            Room = room ?? throw new ArgumentNullException(nameof(room));
            Other = other;
            X = x;
            Y = y;
        }

        public string Room { get; }
        public string Other { get; }
        public float X { get; }
        public float Y { get; }
    }
}
