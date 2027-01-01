using System.Collections.Generic;

namespace SS3D.Systems.Examine
{
    /// <summary>What a look at a smoke or a cigarette pack adds, in the Examine string table, with the English text.</summary>
    public static class ExamineSmokingKeys
    {
        public const string Lit = "examine.smoke.lit";
        public const string LitFallback = "It is lit.";
        public const string HalfSmoked = "examine.smoke.half_smoked";
        public const string HalfSmokedFallback = "It has gone out half smoked.";
        public const string CigarettesLeft = "examine.smoke.cigarettes_left";
        public const string CigarettesLeftFallback = "Cigarettes left: <k=amount>{0}</k>.";
        public const string PackCoupon = "examine.smoke.pack_coupon";
        public const string PackCouponFallback = "There's a coupon on the back of the pack! You can tear it off once it's empty.";
        public const string TornPack = "examine.smoke.torn_pack";
        public const string TornPackFallback = "Discarded cigarette packet";
        public const string TornPackDescription = "examine.smoke.torn_pack_description";
        public const string TornPackDescriptionFallback = "An old cigarette packet with the back torn off, worth less than nothing now.";

        public static IEnumerable<(string Key, string English)> All
        {
            get
            {
                yield return (Lit, LitFallback);
                yield return (HalfSmoked, HalfSmokedFallback);
                yield return (CigarettesLeft, CigarettesLeftFallback);
                yield return (PackCoupon, PackCouponFallback);
                yield return (TornPack, TornPackFallback);
                yield return (TornPackDescription, TornPackDescriptionFallback);
            }
        }
    }
}
