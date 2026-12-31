using System;
using System.Collections.Generic;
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

        public static string Answer(params (string Channel, string Text)[] lines)
        {
            List<string> written = new();
            foreach ((string channel, string text) in lines) written.Add($"{{\"channel\": \"{channel}\", \"text\": \"{text}\"}}");
            return $"{{\"why\": \"a reason\", \"say\": [{string.Join(", ", written)}]}}";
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

        public void Say(string channel, string text) => Said.Add((channel, text));

        public void Announce(string text) => Announced.Add(text);

        public void Record(string line) => Records.Add(line);
    }
}
