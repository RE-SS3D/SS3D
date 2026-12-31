using Coimbra.Services.Events;

namespace SS3D.Systems.Comms.Events
{
    /// <summary>Server: a line went out on a chat channel, from a player, a device or the station itself.</summary>
    public partial struct CommsLineSent : IEvent
    {
        public readonly CommsMessage Message;

        /// <summary>The account that sent it; null for a device or the station.</summary>
        public readonly string SenderCkey;

        public CommsLineSent(CommsMessage message, string senderCkey)
        {
            Message = message;
            SenderCkey = senderCkey;
        }
    }
}
