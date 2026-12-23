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

        /// <summary>
        /// How far it shoots a light, in metres. /tg/'s bluespace one reaches whatever is on screen, about seven tiles off;
        /// this is as far as the slanted camera shows a wall well enough to point at a light on it.
        /// </summary>
        public const float ShotRange = 10f;

        /// <summary>Whether a shot from <paramref name="from"/> gets as far as <paramref name="to"/>.</summary>
        public static bool InShotRange(UnityEngine.Vector3 from, UnityEngine.Vector3 to) =>
            (to - from).sqrMagnitude <= ShotRange * ShotRange;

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
