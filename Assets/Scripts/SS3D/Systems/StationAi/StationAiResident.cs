using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Furniture;

namespace SS3D.Systems.StationAi
{
    /// <summary>The mind as its core knows it: what an ion storm, a cut link and someone at the core can do to it.</summary>
    public sealed class StationAiResident : IAiCoreResident
    {
        private const string CrewMark = "{crew}";
        private const string RoomMark = "{room}";
        /// <summary>Behind the first: whatever it asks, nobody comes to harm by it.</summary>
        private const int OddLawPlace = 2;

        private readonly StationAiMind _mind;
        private readonly IStationAiBody _body;
        private readonly IReadOnlyList<string> _rooms;
        private readonly string[] _oddLaws;

        /// <param name="oddLaws">One law a line; lines that start with # are notes.</param>
        public StationAiResident(StationAiMind mind, IStationAiBody body, IReadOnlyList<string> rooms, string oddLaws)
        {
            _mind = mind;
            _body = body;
            _rooms = rooms;
            _oddLaws = ReadLaws(oddLaws);
        }

        public bool IsAnswering => _mind.IsAnswering;

        public bool HasStandardLaws => _mind.Laws.IsStandard;

        public static string[] ReadLaws(string text) =>
            text.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0 && line[0] != '#').ToArray();

        public string GiveOddLaw(Random random)
        {
            IReadOnlyList<StationAiCrewMember> crew = _body.Crew;
            string[] fitting = _oddLaws.Where(law => (crew.Count > 0 || !law.Contains(CrewMark)) && (_rooms.Count > 0 || !law.Contains(RoomMark))).ToArray();
            if (fitting.Length == 0) return "there is no odd law to give it";
            string picked = fitting[random.Next(fitting.Length)];
            if (crew.Count > 0) picked = picked.Replace(CrewMark, crew[random.Next(crew.Count)].Name);
            if (_rooms.Count > 0) picked = picked.Replace(RoomMark, _rooms[random.Next(_rooms.Count)]);
            if (!_mind.Laws.Add(picked, OddLawPlace)) return "it has too many laws";
            _body.Record("an ion storm gave it the law: " + picked);
            _mind.LawsChanged("An ion storm added one just now. The ones above are in force, the new one as much as the rest.");
            return null;
        }

        public string Malfunction() => _mind.Malfunction(null);

        public string CutOff(float seconds) => _mind.CutOff(seconds);

        public void NoticeReset() => _mind.NoticeReset();

        public void ResetLaws() => _mind.ResetLaws();
    }
}
