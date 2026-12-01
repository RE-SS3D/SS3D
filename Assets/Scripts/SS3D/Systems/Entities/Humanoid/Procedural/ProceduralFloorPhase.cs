namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>Where a body is between standing and lying (Phase 4's Downed), as the game's <c>Ragdoll</c> moves it.</summary>
    public enum ProceduralFloorPhase
    {
        /// <summary>On its feet: no floor pose.</summary>
        None,
        /// <summary>Playing the fall for its gait; the fall's travel moves the root.</summary>
        Falling,
        /// <summary>The 0.5 s bone blend from the fall's (or a get-up's) last pose into the lying pose.</summary>
        BlendingDown,
        /// <summary>Lying face down (still or crawling) or face up.</summary>
        Lying,
        /// <summary>A face-up body rolling onto its belly to crawl (the same 0.5 s bone blend).</summary>
        Rolling,
        /// <summary>The 0.5 s bone blend from the lying pose into the get-up's first frame.</summary>
        BlendingUp,
        /// <summary>Playing the get-up; control comes back at 80% and the stance takes over over the rest.</summary>
        GettingUp,
        /// <summary>A ragdoll holds the body (Collapsed or Dead): the body shows its bones as the ragdoll left them and writes none.</summary>
        Ragdolled,
    }
}
