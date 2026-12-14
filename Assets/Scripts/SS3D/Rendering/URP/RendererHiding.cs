using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// Shares <see cref="Renderer.forceRenderingOff"/> between owners that hide renderers for different reasons,
    /// so one showing a renderer never undoes another's hide: worn clothes covering a body part, the field of
    /// view culling a whole person or item (systems/fov.md People, items, wall mounts), an item stored in a container, floor
    /// cover over underfloor objects, and a gun's part that is out of the gun for a moment (a pistol's magazine mid-reload). A
    /// renderer renders when no reason holds.
    /// </summary>
    public static class RendererHiding
    {
        [Flags]
        public enum Reason : byte
        {
            CoveredByClothes = 1 << 0,
            OutOfSight = 1 << 1,
            Stored = 1 << 2,
            UnderfloorCover = 1 << 3,
            PartAway = 1 << 4,
            InUse = 1 << 5,
        }

        private const int PruneAbove = 4096;

        private static readonly Dictionary<Renderer, Reason> Hidden = new(ReferenceComparer<Renderer>.Instance);
        private static readonly List<Renderer> Dead = new();

        public static void Set(Renderer renderer, Reason reason, bool hidden)
        {
            if (renderer == null)
                return;

            Hidden.TryGetValue(renderer, out Reason current);
            Reason next = hidden ? current | reason : current & ~reason;
            if (next == current && renderer.forceRenderingOff == (next != 0))
                return;

            if (next == 0)
                Hidden.Remove(renderer);
            else
                Hidden[renderer] = next;

            renderer.forceRenderingOff = next != 0;
            if (Hidden.Count > PruneAbove)
                PruneDestroyed();
        }

        public static bool IsHidden(Renderer renderer, Reason reason) =>
            renderer != null && Hidden.TryGetValue(renderer, out Reason current) && (current & reason) != 0;

        private static void PruneDestroyed()
        {
            Dead.Clear();
            foreach (Renderer renderer in Hidden.Keys)
            {
                if (renderer == null)
                    Dead.Add(renderer);
            }

            foreach (Renderer renderer in Dead)
                Hidden.Remove(renderer);
        }

        // Play sessions without a domain reload must not inherit the last session's renderers.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => Hidden.Clear();
    }
}
