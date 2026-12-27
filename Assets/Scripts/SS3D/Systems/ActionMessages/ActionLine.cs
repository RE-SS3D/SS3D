namespace SS3D.Systems.ActionMessages
{
    /// <summary>A received action line, formatted for this viewer.</summary>
    public readonly struct ActionLine
    {
        /// <summary><see cref="ActorId"/> of a line that names nobody as doing it.</summary>
        public const int NoActor = -1;

        public ActionLine(string markup, bool aimedAtViewer, bool hostile, bool gesture = false, int actorId = NoActor)
        {
            Markup = markup;
            AimedAtViewer = aimedAtViewer;
            Hostile = hostile;
            Gesture = gesture;
            ActorId = actorId;
        }

        /// <summary>The line as rich text, its names coloured (<see cref="ActionNameColours"/>), for the action feed.</summary>
        public string Markup { get; }

        /// <summary>The line as plain text, for the chat log.</summary>
        public string Text => ActionNameColours.Strip(Markup);

        /// <summary>Someone else did this to the viewer (<see cref="ActionMessageSubSystem.IsAimedAtViewer"/>).</summary>
        public bool AimedAtViewer { get; }

        /// <summary>Done to harm someone, or an injury (<see cref="ActionMessageKeys.IsHostile"/>); the viewer may only be watching.</summary>
        public bool Hostile { get; }

        /// <summary>Body language (<see cref="ActionMessageKeys.IsGesture"/>), which the feed gives its own icon.</summary>
        public bool Gesture { get; }

        /// <summary>The network object id of who did it, as two people can read the same.</summary>
        public int ActorId { get; }
    }
}
