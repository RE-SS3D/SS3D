namespace SS3D.Systems.StationAi
{
    /// <summary>
    /// Something the station AI can do to the station (station-ai effort, Decision 3). The server decides here, at the
    /// moment it happens, whether it can: the model answered seconds after it read how things stood.
    /// </summary>
    public interface IStationAction
    {
        /// <param name="target">What to do it to, by the name the brief gives it.</param>
        /// <param name="deed">What to do, in the brief's words ("open").</param>
        StationAiDeed Do(string target, string deed);

        /// <summary>It goes offline for a reason outside the story: undoes whatever it still holds, and says what that was.</summary>
        string LetGo();
    }

    /// <summary>What came of something it did, as its log tells it.</summary>
    public readonly struct StationAiDeed
    {
        public StationAiDeed(bool isDone, string text)
        {
            IsDone = isDone;
            Text = text;
        }

        public bool IsDone { get; }
        public string Text { get; }
    }
}
