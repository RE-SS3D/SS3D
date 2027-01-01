using System.Collections.Generic;

namespace SS3D.Systems.Examine
{
    /// <summary>What a look at a hydroponics tray adds (botany.md §2), in the Examine texts (Examine.ftl), with the English.</summary>
    public static class ExamineBotanyKeys
    {
        public const string Empty = "examine.botany.empty";
        public const string EmptyFallback = "Nothing is planted in it.";
        public const string Grows = "examine.botany.grows";
        public const string GrowsFallback = "{0} grows in it.";
        public const string Dead = "examine.botany.dead";
        public const string DeadFallback = "The {0} in it is <k=warn>dead</k>.";
        public const string Ready = "examine.botany.ready";
        public const string ReadyFallback = "It is <k=good>ready to harvest</k>.";
        public const string Unhealthy = "examine.botany.unhealthy";
        public const string UnhealthyFallback = "It looks <k=warn>unhealthy</k>.";
        public const string Water = "examine.botany.water";
        public const string WaterFallback = "Water: <k=amount>{0}</k> of {1}.";
        public const string Nutriment = "examine.botany.nutriment";
        public const string NutrimentFallback = "Nutriment: <k=amount>{0}</k> of {1}.";
        public const string Weeds = "examine.botany.weeds";
        public const string WeedsFallback = "It is <k=warn>full of weeds</k>.";
        public const string Pests = "examine.botany.pests";
        public const string PestsFallback = "It is <k=warn>full of tiny worms</k>.";
        public const string Toxic = "examine.botany.toxic";
        public const string ToxicFallback = "It is <k=warn>toxic</k>.";

        public static IEnumerable<(string Key, string English)> All
        {
            get
            {
                yield return (Empty, EmptyFallback);
                yield return (Grows, GrowsFallback);
                yield return (Dead, DeadFallback);
                yield return (Ready, ReadyFallback);
                yield return (Unhealthy, UnhealthyFallback);
                yield return (Water, WaterFallback);
                yield return (Nutriment, NutrimentFallback);
                yield return (Weeds, WeedsFallback);
                yield return (Pests, PestsFallback);
                yield return (Toxic, ToxicFallback);
            }
        }
    }
}
