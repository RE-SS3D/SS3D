using System.IO;
using SS3D.Core;
using SS3D.Systems.Rounds;

namespace SS3D.Systems.Computers
{
    /// <summary>
    /// The server half of an app: one per device that has it, from when it is installed until it is removed. It holds what
    /// the app keeps on the device, says what the screen is sent, and answers what is done in it.
    /// <para>
    /// This is where an app meets the rest of the game. It subscribes to its system in <see cref="OnInstalled"/> and lets go
    /// in <see cref="OnRemoved"/>, so it hears of things whether or not it is open, and the system never knows about devices.
    /// It lives in that system's folder.
    /// </para>
    /// </summary>
    public abstract class ComputerApp : IComputerAppHalf
    {
        public abstract string Id { get; }

        /// <summary>There is something new in it, so the home page marks it. When that changes, call <see cref="ComputerDevice.ServerChanged"/>.</summary>
        public virtual bool HasNews => false;

        /// <summary>
        /// What is open in it is the card's, so when the card changes it starts again, both halves of it. Say false for an app
        /// that is the device's own, where that would only lose what is half done.
        /// </summary>
        public virtual bool IsTheCards => true;

        /// <summary>The longest text one input may carry; longer ones are dropped. None by default.</summary>
        public virtual int MaxTextLength => 0;

        /// <summary>The device it is on: its card, signal, position and alerts.</summary>
        protected ComputerDevice Device { get; private set; }

        /// <summary>The time on the station now, as 12:34.</summary>
        protected static string StationTime => StationClock.At(SubSystems.TryGet(out RoundSubSystem round) ? round.CurrentTimerSeconds : 0);

        /// <summary>Whether it is the app on the screen now.</summary>
        protected bool IsOpen => Device != null && Device.OpenApp == this;

        /// <summary>What its view reads, in the same order. Sent only while it is open.</summary>
        public virtual void Write(BinaryWriter data)
        {
        }

        /// <summary>Something done in the app while it was open, by someone who has the device.</summary>
        public virtual void Input(in ComputerInput input)
        {
        }

        public virtual void OnOpened()
        {
        }

        public virtual void OnClosed()
        {
        }

        /// <summary>The device ran for this long, about once a second, whether or not the app is open.</summary>
        public virtual void Run(float seconds)
        {
        }

        /// <summary>The device was shut down or ran flat.</summary>
        public virtual void OnWentDark()
        {
        }

        protected virtual void OnInstalled()
        {
        }

        protected virtual void OnRemoved()
        {
        }

        /// <summary>What <see cref="Write"/> gives has changed; sent to the screen if the app is open.</summary>
        protected void Changed()
        {
            if (IsOpen)
            {
                Device.ServerChanged();
            }
        }

        internal void Attach(ComputerDevice device)
        {
            Device = device;
            OnInstalled();
        }

        internal void Detach()
        {
            OnRemoved();
            Device = null;
        }
    }
}
