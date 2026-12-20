using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// Client: the requests that change how the station is lit on this client alone, each kept by the thing that made it.
    /// <list type="bullet">
    /// <item><b>Fullbright</b>: the one writer of <c>_SS3DAuthoringFullbright</c>, the station shader's fullbright switch
    /// (<c>StationFlatLighting.hlsl</c>). The map editor's authoring light, the editor toolbar's Flat shading and a ghost's
    /// darkness toggle (<c>observer.md</c> §3) each hold a request; the switch is on while any request is. Each used to
    /// write the global itself, so one turning off undid another that was still on.</item>
    /// <item><b>Ambient floor</b>: the least ambient level the station is drawn at, over whatever the volume says
    /// (<see cref="StationShadingFeature.Publish"/>). A ghost's darkness toggle lifts the dark this way.</item>
    /// </list>
    /// The requests are a <c>static readonly</c> collection, not session state: each holder takes its own off when it goes,
    /// and Play Mode entry clears them (contributor-scale debt E1 gives such collections an owner).
    /// </summary>
    public static class StationLightingRequests
    {
        public const string FullbrightGlobal = "_SS3DAuthoringFullbright";

        private static readonly HashSet<object> FullbrightHolders = new();
        private static readonly Dictionary<object, float> AmbientFloors = new();
        private static readonly int FullbrightGlobalId = Shader.PropertyToID(FullbrightGlobal);

        /// <summary>True while any holder wants fullbright.</summary>
        public static bool IsFullbright => FullbrightHolders.Count > 0;

        /// <summary>The highest ambient floor any holder asks for; 0 leaves the volume's ambient as it is.</summary>
        public static float AmbientFloor
        {
            get
            {
                float floor = 0f;
                foreach (float requested in AmbientFloors.Values)
                {
                    floor = Mathf.Max(floor, requested);
                }

                return floor;
            }
        }

        /// <summary>Puts <paramref name="holder"/>'s fullbright request on or takes it off, and writes the switch.</summary>
        public static void SetFullbright(object holder, bool on)
        {
            if (holder == null)
                return;

            if (on)
                FullbrightHolders.Add(holder);
            else
                FullbrightHolders.Remove(holder);

            ApplyFullbright();
        }

        /// <summary>Sets <paramref name="holder"/>'s ambient floor; 0 or less takes its request off.</summary>
        public static void SetAmbientFloor(object holder, float floor)
        {
            if (holder == null)
                return;

            if (floor > 0f)
                AmbientFloors[holder] = floor;
            else
                AmbientFloors.Remove(holder);
        }

        /// <summary>Writes the fullbright switch again, for when something else (a domain reload) may have reset the global.</summary>
        public static void ApplyFullbright() => Shader.SetGlobalFloat(FullbrightGlobalId, IsFullbright ? 1f : 0f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRequests()
        {
            FullbrightHolders.Clear();
            AmbientFloors.Clear();
            ApplyFullbright();
        }
    }
}
