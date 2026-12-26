namespace SS3D.Systems.Shuttles
{
    /// <summary>Something a grid takes along (<see cref="ShuttleGrid.AddPassenger"/>): a body, the loose items aboard.</summary>
    public interface IGridPassenger
    {
        /// <summary>The grid was moved by <paramref name="shift"/>: what isn't its child goes along, and so does what is kept in world terms.</summary>
        void Carry(in GridShift shift);

        /// <summary>After the physics scene took over the new places: what lay still goes back to sleep.</summary>
        void Rest();

        /// <summary>The grid goes away.</summary>
        void Leave();
    }
}
