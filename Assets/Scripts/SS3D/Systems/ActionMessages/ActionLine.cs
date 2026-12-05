using SS3D.Systems.Entities;

namespace SS3D.Systems.ActionMessages
{
    /// <summary>A received action line, formatted for this viewer.</summary>
    public readonly struct ActionLine
    {
        public ActionLine(string text, Entity actor, ActionVisibility level, bool aimedAtViewer, bool hostile, bool gesture = false)
        {
            Text = text;
            Actor = actor;
            Level = level;
            AimedAtViewer = aimedAtViewer;
            Hostile = hostile;
            Gesture = gesture;
        }

        public string Text { get; }

        /// <summary>The character the chip anchors to; null for a line with no visible actor.</summary>
        public Entity Actor { get; }

        public ActionVisibility Level { get; }

        public bool AimedAtViewer { get; }

        public bool Hostile { get; }

        /// <summary>
        /// A gesture (<see cref="ActionMessageKeys.IsGesture"/>): the chip wears the speech chip's look and its gesture icon
        /// instead of the quiet italic action look, and the text carries coloured names as rich text.
        /// </summary>
        public bool Gesture { get; }
    }
}
