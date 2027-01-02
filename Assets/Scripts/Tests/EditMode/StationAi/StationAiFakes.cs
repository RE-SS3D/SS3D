using System;
using System.Collections.Generic;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.StationAi;

namespace EditorTests.StationAi
{
    /// <summary>A model that answers only when the test says so.</summary>
    internal sealed class ScriptedModel : IStationAiModel
    {
        private readonly List<(StationAiRequest Request, Action<StationAiReply> Done)> _open = new();

        public List<StationAiRequest> Requests { get; } = new();

        public bool IsDisposed { get; private set; }

        public StationAiRequest Last => Requests[^1];

        public int Open => _open.Count;

        public void Ask(StationAiRequest request, Action<StationAiReply> done)
        {
            Requests.Add(request);
            _open.Add((request, done));
        }

        public void Dispose() => IsDisposed = true;

        public void Reply(StationAiReply reply)
        {
            Action<StationAiReply> done = _open[0].Done;
            _open.RemoveAt(0);
            done(reply);
        }

        public void Say(params (string Channel, string Text)[] lines) => Reply(StationAiReply.Answered(Answer(lines), new StationAiUsage(3000, 100, 50)));

        /// <summary>Answers with doors to work, and maybe a line on Medical.</summary>
        public void Work(string line, params (string Door, string Deed)[] doors)
        {
            List<string> written = new();
            foreach ((string door, string deed) in doors) written.Add($"{{\"door\": \"{door}\", \"do\": \"{deed}\"}}");
            string say = line == null ? "" : $"{{\"channel\": \"Medical\", \"text\": \"{line}\"}}";
            Reply(StationAiReply.Answered($"{{\"why\": \"a reason\", \"say\": [{say}], \"doors\": [{string.Join(", ", written)}]}}", new StationAiUsage(3000, 100, 50)));
        }

        public static string Answer(params (string Channel, string Text)[] lines)
        {
            List<string> written = new();
            foreach ((string channel, string text) in lines) written.Add($"{{\"channel\": \"{channel}\", \"text\": \"{text}\"}}");
            return $"{{\"why\": \"a reason\", \"say\": [{string.Join(", ", written)}]}}";
        }
    }

    /// <summary>A door a test can break in every way a real one breaks.</summary>
    internal sealed class FakeDoor : IStationAiDoor
    {
        public bool IsLinked { get; set; } = true;
        public bool HasPower { get; set; } = true;
        public bool IsOpen { get; set; }
        public bool IsBolted { get; set; }
        public bool IsWelded { get; set; }
        public bool IsSealed { get; set; }
        public bool BoltsAnswer { get; set; } = true;
        public bool IsBlocked { get; set; }
        public int Uses { get; private set; }

        public bool IsStuck { get; set; }

        public void Open() => IsOpen = true;
        public void LiftFirelock() => IsSealed = IsStuck;
        public void Close() => IsOpen = IsBlocked;
        public void SetBolted(bool bolted) => IsBolted = bolted;
        public void LogUse() => Uses++;
    }

    internal sealed class FakeAir : IStationAiAir
    {
        public bool HasPower { get; set; } = true;
        public float PressureKpa { get; set; } = 101f;
        public AirAlarmPresetMode Mode { get; set; }
        public bool Warns { get; set; } = true;
    }

    /// <summary>Cameras a test points where it likes; one in each of Medbay and Storage.</summary>
    internal sealed class FakeEyes : IStationAiEyes
    {
        public List<StationAiCameraReading> Hung { get; } = new() { new("Medbay", true, true), new("Storage", true, true) };
        public List<StationAiSighting> People { get; } = new();

        public IEnumerable<StationAiCameraReading> Cameras => Hung;
        public IEnumerable<StationAiSighting> Seen => People;
    }

    /// <summary>Equipment that reports what the test puts in it.</summary>
    internal sealed class ScriptedSense : IStationSense
    {
        public Queue<StationAiReport> News { get; } = new();

        public IEnumerable<string> Standing => new[] { "Alarms now: none." };

        public IEnumerable<StationAiReport> Sense(double now)
        {
            while (News.Count > 0) yield return News.Dequeue();
        }
    }

    /// <summary>Writes down what the AI did to the station.</summary>
    internal sealed class RecordedBody : IStationAiBody
    {
        public List<(string Channel, string Text)> Said { get; } = new();
        public List<string> Announced { get; } = new();
        public List<string> Records { get; } = new();

        public IReadOnlyList<StationAiCrewMember> Crew { get; set; } = new[]
        {
            new StationAiCrewMember("Ana Reyes", "Doctor"), new StationAiCrewMember("Milo Finch", "Assistant"),
        };

        public List<(string Room, string Accounts, string Text, bool IsUrgent)> Aloud { get; } = new();

        /// <summary>Whether a camera there still works.</summary>
        public bool HasVoice { get; set; } = true;

        public void Say(string channel, string text) => Said.Add((channel, text));

        public bool SayAloud(string room, IReadOnlyList<string> accounts, string text, bool isUrgent)
        {
            if (HasVoice) Aloud.Add((room, string.Join(",", accounts), text, isUrgent));
            return HasVoice;
        }

        public void Announce(string text) => Announced.Add(text);

        public List<string> AnnouncedAsItself { get; } = new();

        public void AnnounceAsItself(string text) => AnnouncedAsItself.Add(text);

        public List<string> Faces { get; } = new();

        public void ShowFace(string face) => Faces.Add(face);

        public void Record(string line) => Records.Add(line);

        public List<StationAiCallRecord> Calls { get; } = new();

        public void Record(StationAiCallRecord call) => Calls.Add(call);
    }
}
