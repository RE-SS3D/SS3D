namespace SS3D.Systems.Health
{
    /// <summary>
    /// Damage payload applied to a body zone (melee and future combat sources).
    /// </summary>
    public struct MeleeDamagePacket
    {
        public float Brute;
        public float Burn;
        public bool CanSever;
        /// <summary>Side of the victim's midline the hit landed on; <see cref="HitSide.Center"/> when unknown.</summary>
        public HitSide Side;

        public MeleeDamagePacket(float brute, float burn = 0f, bool canSever = false, HitSide side = HitSide.Center)
        {
            Brute = brute;
            Burn = burn;
            CanSever = canSever;
            Side = side;
        }
    }
}
