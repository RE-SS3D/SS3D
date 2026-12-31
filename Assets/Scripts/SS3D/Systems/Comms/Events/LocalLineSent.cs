using Coimbra.Services.Events;
using SS3D.Systems.Entities;

namespace SS3D.Systems.Comms.Events
{
    /// <summary>Server: someone said something out loud, for whatever listens in the room.</summary>
    public partial struct LocalLineSent : IEvent
    {
        public readonly Entity Speaker;
        public readonly string Text;
        public readonly SpeechMode Mode;

        public LocalLineSent(Entity speaker, string text, SpeechMode mode)
        {
            Speaker = speaker;
            Text = text;
            Mode = mode;
        }
    }
}
