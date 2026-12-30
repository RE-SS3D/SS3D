namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>What a swing strikes (<see cref="SwingTarget"/>): how hard it comes back up the arm (<see cref="StrikeKickback"/>).</summary>
    public enum StruckKind
    {
        /// <summary>The air or the floor: the swing goes on through.</summary>
        Nothing = 0,
        /// <summary>A wall, a machine, furniture: it gives nothing.</summary>
        Solid = 1,
        /// <summary>A body or a creature, which gives way and takes most of the blow.</summary>
        Body = 2,
        /// <summary>A loose item, knocked away.</summary>
        Item = 3,
    }
}
