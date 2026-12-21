#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using SS3D.Attributes;
using UnityEngine;

namespace SS3D.Systems.Area
{
    /// <summary>
    /// Server: the areas something is warning about right now (a turning emergency beacon), kept by whoever warns. An
    /// area's lights go down to their emergency glow while it is in one.
    /// </summary>
    public static class AreaCrisis
    {
        private static readonly Dictionary<object, AreaId> AreaBySource = new();

        /// <summary>Something started or stopped warning about an area.</summary>
        public static event Action<AreaId> Changed;

        /// <summary><paramref name="source"/> warns about <paramref name="area"/>, and no longer about any other.</summary>
        public static void Raise(object source, AreaId area)
        {
            bool warned = AreaBySource.TryGetValue(source, out AreaId before);
            if (warned && before == area)
                return;

            AreaBySource[source] = area;
            if (warned)
                Changed?.Invoke(before);

            Changed?.Invoke(area);
        }

        public static void Clear(object source)
        {
            if (AreaBySource.Remove(source, out AreaId area))
                Changed?.Invoke(area);
        }

        public static bool IsIn(AreaId area)
        {
            foreach (AreaId warned in AreaBySource.Values)
            {
                if (warned == area)
                    return true;
            }

            return false;
        }

        /// <summary>Warnings name the round's areas; each source clears its own, so none should be left.</summary>
        [SessionReset(StateScope.Round)]
        private static int ClearWarnings()
        {
            int found = AreaBySource.Count;
            AreaBySource.Clear();
            return found;
        }

        [SessionReset(StateScope.Domain)]
        private static int ClearStatics()
        {
            AreaBySource.Clear();
            Changed = null;
            return 0;
        }
    }
}
