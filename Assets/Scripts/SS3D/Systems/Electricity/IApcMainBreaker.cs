namespace SS3D.Systems.Electricity
{
    /// <summary>An APC's main breaker, for what trips it from outside its panel.</summary>
    public interface IApcMainBreaker
    {
        bool MainBreakerOn { get; }

        /// <summary>Server: it trips with a crackle of sparks, and the room is dark until someone resets it at the panel.</summary>
        void ServerTripMainBreaker();
    }
}
