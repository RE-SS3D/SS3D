namespace SS3D.Systems.Entities.Grabbing
{
    /// <summary>Server: someone let go of in the air, thrown (<see cref="BodyThrow"/>) or slammed on a table. Their <c>BodyDraggable</c> ticks it.</summary>
    internal interface IBodyFlight
    {
        /// <summary>Every physics step. False once it is over and has cleaned up after itself.</summary>
        bool ServerTick();

        /// <summary>Another flight takes over.</summary>
        void ServerEnd();
    }
}
