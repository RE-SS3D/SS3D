namespace SS3D.Systems.Botany
{
    /// <summary>An item that carries a plant's genes: a seed packet, produce, a graft. The plant analyzer reads it.</summary>
    public interface IGenomeCarrier
    {
        SeedGenome Genome { get; }

        /// <summary>Server: the genes it carries, in place of its crop's own.</summary>
        void ServerSet(SeedGenome genome);
    }
}
