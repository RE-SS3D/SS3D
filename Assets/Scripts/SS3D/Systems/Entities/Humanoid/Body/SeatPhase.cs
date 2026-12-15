namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>Where a seat's sitter is: replicated on the seat (<c>SeatAnchor</c>, through <see cref="ISeat"/>), so every peer animates the same way.</summary>
    public enum SeatPhase : byte
    {
        /// <summary>Nobody sits here.</summary>
        Empty = 0,
        /// <summary>The sitter is lowering onto the seat (<see cref="SeatRules.SitDownSeconds"/>).</summary>
        SittingDown = 1,
        /// <summary>The sitter sits.</summary>
        Seated = 2,
        /// <summary>The sitter is getting up and stepping off (<see cref="SeatRules.GetUpSeconds"/>).</summary>
        GettingUp = 3,
    }
}
