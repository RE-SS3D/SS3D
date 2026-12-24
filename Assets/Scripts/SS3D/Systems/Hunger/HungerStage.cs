namespace SS3D.Systems.Hunger
{
    /// <summary>How hungry a body is, as anyone can tell (hunger.md §2). Worse stages have higher values.</summary>
    public enum HungerStage : byte
    {
        NotHungry = 0,
        Slightly = 1,
        Moderately = 2,
        Very = 3,
    }
}
