using SS3D.Systems.Health;

namespace SS3D.Systems.ActionMessages
{
    /// <summary>The action lines of smoking (action-messages.md); their English is in <c>ActionMessageKeys</c>.</summary>
    public static class SmokingLines
    {
        public const string Lit = "action.smoke_lit";
        public const string LitFor = "action.smoke_lit_for";
        public const string NoAir = "action.smoke_no_air";
        public const string PutOut = "action.smoke_put_out";
        public const string BurntOut = "action.smoke_burnt_out";
        public const string BigCloud = "action.smoke_big_cloud";
        public const string InFace = "action.smoke_in_face";
        public const string Coughs = Addiction.CoughsLine;
        public const string PackEmpty = "action.cigarette_pack_empty";
        public const string Coupon = "action.cigarette_pack_coupon";
        public const string Dipped = "action.smoke_dipped";
        public const string DippedInPuddle = "action.smoke_dipped_puddle";
        public const string GoesOff = "action.smoke_goes_off";
    }
}
