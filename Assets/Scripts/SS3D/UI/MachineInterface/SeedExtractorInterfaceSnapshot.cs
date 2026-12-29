using SS3D.Systems.Botany;

namespace SS3D.UI.MachineInterface
{
    /// <summary>What the seed extractor's panel shows: the piles of seeds in it.</summary>
    public struct SeedExtractorInterfaceSnapshot
    {
        public int MachineObjectId;

        public string InterfaceId;

        public string Subtitle;

        public SeedPile[] Piles;

        /// <summary>Packets in it, over all piles.</summary>
        public int Stored;
    }
}
