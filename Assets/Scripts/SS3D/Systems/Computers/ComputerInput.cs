using FishNet.Connection;
using SS3D.Systems.Inventory.Containers;

namespace SS3D.Systems.Computers
{
    /// <summary>Something done in an app: what (the app's own number for it), with what, and by whom. Untrusted until the app checks it.</summary>
    public readonly struct ComputerInput
    {
        public ComputerInput(byte action, int value = 0, string text = "", NetworkConnection sender = null, Hand hand = null)
        {
            Action = action;
            Value = value;
            Text = text ?? string.Empty;
            Sender = sender;
            Hand = hand;
        }

        public byte Action { get; }

        public int Value { get; }

        /// <summary>Never longer than the app's <see cref="ComputerApp.MaxTextLength"/>.</summary>
        public string Text { get; }

        public NetworkConnection Sender { get; }

        /// <summary>The sender's selected hand.</summary>
        public Hand Hand { get; }
    }
}
