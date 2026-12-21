namespace SS3D.Systems.Entities.Observing
{
    /// <summary>How much of the dark a ghost sees through (<c>observer.md</c> §3, /tg/ "Toggle Darkness").</summary>
    public enum GhostLightingLevel : byte
    {
        /// <summary>The station's own lights, as the living see them.</summary>
        Real = 0,
        Medium = 1,
        High = 2,
        /// <summary>Everything lit, as the map editor's authoring light.</summary>
        Fullbright = 3,
    }

    /// <summary>
    /// The ghost's darkness levels and their order. /tg/ <c>observer.dm</c> "Toggle Darkness" cycles
    /// visible → medium → high → fullbright → visible, and a ghost starts at medium (<c>LIGHTING_CUTOFF_MEDIUM</c>):
    /// ghosts see better than the living unless they choose not to.
    /// </summary>
    public static class GhostLightingRules
    {
        /// <summary>What a ghost starts at, /tg/'s observer <c>lighting_cutoff</c> (owner, 2026-12-20).</summary>
        public const GhostLightingLevel Default = GhostLightingLevel.Medium;

        /// <summary>The ambient floors for Medium and High: /tg/'s cutoffs, 15 and 30 out of 100.</summary>
        public const float MediumAmbient = 0.15f;
        public const float HighAmbient = 0.3f;

        /// <summary>The level after <paramref name="level"/>, wrapping from Fullbright back to Real.</summary>
        public static GhostLightingLevel Next(GhostLightingLevel level) => level switch
        {
            GhostLightingLevel.Real => GhostLightingLevel.Medium,
            GhostLightingLevel.Medium => GhostLightingLevel.High,
            GhostLightingLevel.High => GhostLightingLevel.Fullbright,
            _ => GhostLightingLevel.Real,
        };

        /// <summary>The least ambient the station is drawn at for <paramref name="level"/>; Fullbright uses the fullbright switch instead.</summary>
        public static float AmbientFloor(GhostLightingLevel level) => level switch
        {
            GhostLightingLevel.Medium => MediumAmbient,
            GhostLightingLevel.High => HighAmbient,
            _ => 0f,
        };

        public static bool IsFullbright(GhostLightingLevel level) => level == GhostLightingLevel.Fullbright;

        /// <summary>A saved level read back: anything out of range is the default.</summary>
        public static GhostLightingLevel FromSaved(int saved) =>
            saved >= (int)GhostLightingLevel.Real && saved <= (int)GhostLightingLevel.Fullbright ? (GhostLightingLevel)saved : Default;

        /// <summary>The one-word name the slot's tooltip shows.</summary>
        public static string Label(GhostLightingLevel level) => level switch
        {
            GhostLightingLevel.Real => "Station lights",
            GhostLightingLevel.Medium => "Dim",
            GhostLightingLevel.High => "Bright",
            _ => "Fullbright",
        };
    }
}
