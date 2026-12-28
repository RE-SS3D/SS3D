namespace SS3D.Systems.Substances
{
    /// <summary>What a body can come to need (chemistry.md §8c), as /tg/ groups its drugs (<c>generic_addictions.dm</c>).</summary>
    public enum AddictionKind : byte
    {
        None = 0,
        Nicotine = 1,
        Alcohol = 2,
        Opioid = 3,
    }
}
