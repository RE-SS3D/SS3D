namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>Where a disposal unit's pump draws from.</summary>
    public interface IDisposalRoom
    {
        /// <summary>The air's temperature where the unit stands, K; 0 with no air to draw.</summary>
        float Kelvin { get; }

        /// <summary>Moves up to <paramref name="moles"/> of the room's mix into <paramref name="air"/>.</summary>
        void Draw(float moles, DisposalAir air);
    }
}
