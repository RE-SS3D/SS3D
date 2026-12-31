namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>The outlet's, parcel's, tagger's and sorting pipe's examine lines in the Examine string table, with their English text.</summary>
    public static class DisposalExamineKeys
    {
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
        public const string Barcode = "examine.disposal.barcode";
        public const string BarcodeFallback = "There's a barcode on its side. The package is marked for export.";
        public const string TaggerSet = "examine.disposal.tagger";
        public const string TaggerSetFallback = "It is set to {0}.";
        public const string SortsThese = "examine.disposal.sorts";
        public const string SortsTheseFallback = "It is tagged with: {0}.";
        public const string SortsNothing = "examine.disposal.sorts_nothing";
        public const string SortsNothingFallback = "It has no sorting tags set.";
        public const string SortsWrapped = "examine.disposal.sorts_wrapped";
        public const string SortsWrappedFallback = "It sorts wrapped parcels.";
        public const string SortingPipe = "examine.disposal.sorting_pipe";
        public const string SortingPipeFallback = "An underfloor disposal pipe with a sorting mechanism.";
        public const string WrapSortingPipe = "examine.disposal.wrap_sorting_pipe";
        public const string WrapSortingPipeFallback = "An underfloor disposal pipe which sorts wrapped and unwrapped objects.";

        public const string LargeParcel = "examine.disposal.large_parcel";
        public const string LargeParcelFallback = "large parcel";
        public const string LargeParcelAbout = "examine.disposal.large_parcel_about";
        public const string LargeParcelAboutFallback = "A large wrapped parcel.";

        public const string TaggerMounted = "examine.disposal.tagger_mounted";
        public const string TaggerMountedFallback = "A destination tagger is hanging on the side.";
        public const string TaggerMountEmpty = "examine.disposal.tagger_mount_empty";
        public const string TaggerMountEmptyFallback = "The destination tagger mount is empty.";

        public const string DispenserSet = "examine.disposal.dispenser";
        public const string DispenserSetFallback = "It is set to lay a {0}.";

        public const string AimHint = "examine.disposal.aim_hint";
        public const string AimHintFallback = "{0} · {1} turns it, Shift+{1} mirrors it";
        public const string OutOfReach = "examine.disposal.out_of_reach";
        public const string OutOfReachFallback = "Out of reach";

        /// <summary>Every line with its English text, for the string table seed.</summary>
        public static readonly (string Key, string Value)[] All =
        {
            (ThrowNear, ThrowNearFallback), (ThrowMiddle, ThrowMiddleFallback),
            (ThrowFar, ThrowFarFallback), (ThrowEmagged, ThrowEmaggedFallback), (Tag, TagFallback), (TaggerSet, TaggerSetFallback), (Barcode, BarcodeFallback), (SortsThese, SortsTheseFallback),
            (SortsNothing, SortsNothingFallback), (SortsWrapped, SortsWrappedFallback), (SortingPipe, SortingPipeFallback),
            (WrapSortingPipe, WrapSortingPipeFallback), (LargeParcel, LargeParcelFallback),
            (LargeParcelAbout, LargeParcelAboutFallback), (TaggerMounted, TaggerMountedFallback),
            (TaggerMountEmpty, TaggerMountEmptyFallback), (DispenserSet, DispenserSetFallback),
            (AimHint, AimHintFallback), (OutOfReach, OutOfReachFallback),
        };
    }
}
