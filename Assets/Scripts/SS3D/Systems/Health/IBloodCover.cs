namespace SS3D.Systems.Health
{
    /// <summary>
    /// Something that keeps a body's blood from showing, such as an intact sealed suit. Put it on a
    /// worn item, or on the body itself for an effect. <see cref="WoundVfx"/> combines every cover it
    /// finds. Every peer asks, so answer from synced state.
    /// </summary>
    public interface IBloodCover
    {
        /// <summary>Zones whose blood this keeps in right now.</summary>
        BodyZoneMask BloodKeptIn { get; }
    }
}
