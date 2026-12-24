namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// The light replacer's counts (cleaning.md §3, /tg/'s <c>/obj/item/lightreplacer</c>): lights in it, and the fragments
    /// of broken ones that make another. Apart from <see cref="LightReplacer"/> so they can be tested alone.
    /// </summary>
    public static class LightReplacerRules
    {
        public const int StartingLights = 10;

        public const int MaxLights = 20;

        /// <summary>Broken lights or glass shards that make one light.</summary>
        public const int FragmentsPerLight = 4;

        /// <summary>Lights a sheet of glass makes.</summary>
        public const int LightsPerSheet = 5;

        public static int Add(int lights, int more) => System.Math.Clamp(lights + more, 0, MaxLights);

        /// <summary>Takes a fragment in; the fourth makes a light. True when it did.</summary>
        public static bool AddFragment(ref int lights, ref int fragments)
        {
            fragments++;
            if (fragments < FragmentsPerLight)
            {
                return false;
            }

            fragments = 0;
            lights = Add(lights, 1);
            return true;
        }
    }
}
