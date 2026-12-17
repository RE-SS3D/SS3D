namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>The disposal unit's, outlet's, parcel's and tagger's examine lines in the Examine string table, with their English text.</summary>
    public static class DisposalExamineKeys
    {
        public const string Ready = "examine.disposal.ready";
        public const string ReadyFallback = "It is pressurized.";
        public const string Pressurizing = "examine.disposal.pressurizing";
        public const string PressurizingFallback = "It is pressurizing.";
        public const string Off = "examine.disposal.off";
        public const string OffFallback = "Its pump is off.";
        public const string Loaded = "examine.disposal.loaded";
        public const string LoadedFallback = "Something is inside.";
        public const string Handle = "examine.disposal.handle";
        public const string HandleFallback = "Its handle is pulled.";
        public const string ThrowNear = "examine.disposal.throw_near";
        public const string ThrowNearFallback = "Its light shows a turtle.";
        public const string ThrowMiddle = "examine.disposal.throw_middle";
        public const string ThrowMiddleFallback = "Its light shows a bumblebee.";
        public const string ThrowFar = "examine.disposal.throw_far";
        public const string ThrowFarFallback = "Its light shows a speeding bullet.";
        public const string ThrowEmagged = "examine.disposal.throw_emagged";
        public const string ThrowEmaggedFallback = "Its light shows a string of swear symbols.";
        public const string Tag = "examine.disposal.tag";
        public const string TagFallback = "Disposal tag: {0}.";
        public const string TaggerSet = "examine.disposal.tagger";
        public const string TaggerSetFallback = "It is set to {0}.";
        public const string SortsThese = "examine.disposal.sorts";
        public const string SortsTheseFallback = "It is tagged with: {0}.";
        public const string SortsNothing = "examine.disposal.sorts_nothing";
        public const string SortsNothingFallback = "It has no sorting tags set.";
        public const string SortsWrapped = "examine.disposal.sorts_wrapped";
        public const string SortsWrappedFallback = "It sorts wrapped parcels.";
        public const string ConstructIs = "examine.disposal.construct_is";
        public const string ConstructIsFallback = "It is a loose {0}.";
        public const string ConstructFaces = "examine.disposal.construct_faces";
        public const string ConstructFacesFallback = "It faces {0}.";
        public const string ConstructAttached = "examine.disposal.construct_attached";
        public const string ConstructAttachedFallback = "It is attached to the underfloor.";
        public const string PanelOpen = "examine.disposal.panel_open";
        public const string PanelOpenFallback = "The screws around its power connection are out.";

        /// <summary>Every line with its English text, for the string table seed.</summary>
        public static readonly (string Key, string Value)[] All =
        {
            (Ready, ReadyFallback), (Pressurizing, PressurizingFallback), (Off, OffFallback), (Loaded, LoadedFallback),
            (Handle, HandleFallback), (ThrowNear, ThrowNearFallback), (ThrowMiddle, ThrowMiddleFallback),
            (ThrowFar, ThrowFarFallback), (ThrowEmagged, ThrowEmaggedFallback), (Tag, TagFallback), (TaggerSet, TaggerSetFallback), (SortsThese, SortsTheseFallback),
            (SortsNothing, SortsNothingFallback), (SortsWrapped, SortsWrappedFallback),
            (ConstructIs, ConstructIsFallback), (ConstructFaces, ConstructFacesFallback),
            (ConstructAttached, ConstructAttachedFallback), (PanelOpen, PanelOpenFallback),
        };
    }
}
