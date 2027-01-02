namespace SS3D.Systems.Bots
{
    /// <summary>What a MULEbot is about, as its screen shows it (/tg/ <c>BOT_DELIVER</c> and the rest).</summary>
    public enum MuleMode : byte
    {
        Ready = 0,
        Delivering = 1,
        Returning = 2,

        /// <summary>Something stands in its way.</summary>
        Blocked = 3,

        /// <summary>There is no way to the beacon, or no such beacon any more.</summary>
        Unreachable = 4,
    }

    /// <summary>Where a MULEbot is sent.</summary>
    public enum MuleErrand : byte
    {
        None = 0,
        Deliver = 1,
        GoHome = 2,
    }

    /// <summary>What a MULEbot does at the beacon it came to.</summary>
    public enum MuleArrival : byte
    {
        Nothing = 0,
        Unload = 1,
        PickUp = 2,
    }

    /// <summary>
    /// A MULEbot's orders (bots.md, MULEbot; /tg/ <c>mulebot_control.dm</c>, <c>mulebot_ai.dm</c>): where it is sent, where home
    /// is, and what it does when it gets there. Plain C#, so tests drive it without a map.
    /// </summary>
    public sealed class MuleBrain
    {
        public string Destination { get; set; } = string.Empty;

        public string Home { get; set; } = string.Empty;

        /// <summary>It goes home once it has been to its destination.</summary>
        public bool AutoReturn { get; set; } = true;

        /// <summary>Empty at a beacon, it takes the crate that stands on the beacon's side.</summary>
        public bool AutoPickup { get; set; } = true;

        /// <summary>It says on Cargo's radio what it does.</summary>
        public bool ReportDelivery { get; set; } = true;

        public MuleErrand Errand { get; private set; }

        /// <summary><see cref="MuleMode.Blocked"/> or <see cref="MuleMode.Unreachable"/> while that holds, else Ready.</summary>
        public MuleMode Trouble { get; set; }

        /// <summary>The beacon it is on its way to, or empty.</summary>
        public string Target => Errand switch
        {
            MuleErrand.Deliver => Destination,
            MuleErrand.GoHome => Home,
            _ => string.Empty,
        };

        public MuleMode Mode => Errand switch
        {
            MuleErrand.None => MuleMode.Ready,
            _ when Trouble != MuleMode.Ready => Trouble,
            MuleErrand.GoHome => MuleMode.Returning,
            _ => MuleMode.Delivering,
        };

        public static string Describe(MuleMode mode) => mode switch
        {
            MuleMode.Delivering => "Delivering",
            MuleMode.Returning => "Returning",
            MuleMode.Blocked => "Blocked",
            MuleMode.Unreachable => "Unreachable",
            _ => "Ready",
        };

        /// <summary>Off to the destination; one that is its home counts as going home. False while it is busy, or without one.</summary>
        public bool Go()
        {
            if (Errand != MuleErrand.None || string.IsNullOrEmpty(Destination))
            {
                return false;
            }

            Send(Destination == Home ? MuleErrand.GoHome : MuleErrand.Deliver);
            return true;
        }

        /// <summary>Off home, also in the middle of a delivery. False when it is on its way there, or has none.</summary>
        public bool GoHome()
        {
            if (Errand == MuleErrand.GoHome || string.IsNullOrEmpty(Home))
            {
                return false;
            }

            Send(MuleErrand.GoHome);
            return true;
        }

        public void Stop() => Send(MuleErrand.None);

        /// <summary>What to do at the beacon it stands on.</summary>
        public MuleArrival Arrive(bool loaded) => loaded ? MuleArrival.Unload : AutoPickup ? MuleArrival.PickUp : MuleArrival.Nothing;

        /// <summary>It is done at the beacon it stands on: home next, or it waits.</summary>
        public void Leave()
        {
            bool away = Target != Home;
            Stop();
            if (AutoReturn && away)
            {
                GoHome();
            }
        }

        private void Send(MuleErrand errand)
        {
            Errand = errand;
            Trouble = MuleMode.Ready;
        }
    }
}
