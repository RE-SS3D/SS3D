namespace SS3D.Systems.Health
{
    /// <summary>
    /// Damage payload applied to a body zone (melee and future combat sources).
    /// </summary>
    public struct MeleeDamagePacket
    {
        public float Brute;
        public float Burn;
        /// <summary>Kind of brute this hit carries; only <see cref="BruteType.Slash"/> severs.</summary>
        public BruteType BruteType;
        /// <summary>Side of the victim's midline the hit landed on; <see cref="HitSide.Center"/> when unknown.</summary>
        public HitSide Side;

        public MeleeDamagePacket(
            float brute,
            float burn = 0f,
            BruteType bruteType = BruteType.Blunt,
            HitSide side = HitSide.Center)
        {
            Brute = brute;
            Burn = burn;
            BruteType = bruteType;
            Side = side;
        }

        public bool CanSever => BruteType == BruteType.Slash;
    }
}
