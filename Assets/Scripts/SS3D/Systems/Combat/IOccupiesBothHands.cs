namespace SS3D.Systems.Combat
{
    /// <summary>
    /// A held item that takes the other hand too, some of the time (a fire extinguisher with its safety off), whichever hand
    /// it is in. <see cref="TwoHandedWeaponRules.IsHandReserved"/> asks every peer, so it must answer from synced state.
    /// </summary>
    public interface IOccupiesBothHands
    {
        bool OccupiesBothHands { get; }
    }
}
