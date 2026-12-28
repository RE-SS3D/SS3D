namespace SS3D.Systems.Electricity
{
    /// <summary>An APC's main breaker, for what trips it from outside its panel.</summary>
    public interface IApcMainBreaker
    {
        bool MainBreakerOn { get; }

        /// <summary>Server: its breaker is out for a power failure, or about to be, and comes back by itself (<see cref="ServerFailPower"/>).</summary>
        bool PowerFails { get; }

        /// <summary>Server: it trips with a crackle of sparks, and the room is dark until someone resets it at the panel.</summary>
        void ServerTripMainBreaker();

        /// <summary>
        /// Server: <paramref name="delay"/> seconds from now it cuts out, and comes back by itself after <paramref name="seconds"/>, or sooner when someone resets it at the
        /// panel (/tg/ <c>energy_fail</c>). One that is off already stays off.
        /// </summary>
        void ServerFailPower(float seconds, float delay = 0f);
    }
}
