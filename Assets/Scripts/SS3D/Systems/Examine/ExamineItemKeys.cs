using SS3D.Systems.Inventory.Items;

namespace SS3D.Systems.Examine
{
    /// <summary>String-table keys for the generic lines every item shows (examine.md §7).</summary>
    public static class ExamineItemKeys
    {
        public const string Size = "examine.item.size";
        public const string SizeFallback = "Size: {0}.";

        public const string Stack = "examine.item.stack";
        public const string StackFallback = "<k=amount>{0}</k> in the stack.";

        public const string Labelled = "examine.item.labelled";
        public const string LabelledFallback = "It has a label with some words written on it. Use a hand labeler to remove it.";

        public const string SizeTiny = "examine.item.size.tiny";
        public const string SizeSmall = "examine.item.size.small";
        public const string SizeNormal = "examine.item.size.normal";
        public const string SizeBulky = "examine.item.size.bulky";
        public const string SizeHuge = "examine.item.size.huge";

        public static (string Key, string English) SizeWord(SizeClass size) => size switch
        {
            SizeClass.Tiny => (SizeTiny, "<k=size:tiny>tiny</k>"),
            SizeClass.Small => (SizeSmall, "<k=size:small>small</k>"),
            SizeClass.Bulky => (SizeBulky, "<k=size:bulky>bulky</k>"),
            SizeClass.Huge => (SizeHuge, "<k=size:huge>huge</k>"),
            _ => (SizeNormal, "<k=size:normal>normal</k>"),
        };

        /// <summary>Every key with its English text, for the table seed.</summary>
        public static readonly (string Key, string English)[] All =
        {
            (Size, SizeFallback), (Stack, StackFallback), (Labelled, LabelledFallback),
            SizeWord(SizeClass.Tiny), SizeWord(SizeClass.Small), SizeWord(SizeClass.Normal),
            SizeWord(SizeClass.Bulky), SizeWord(SizeClass.Huge),
        };
    }
}
