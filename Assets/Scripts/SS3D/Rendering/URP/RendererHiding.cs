#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using SS3D.Attributes;
using UnityEngine;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// Shares <see cref="Renderer.forceRenderingOff"/> between owners that hide renderers for different reasons,
    /// so one showing a renderer never undoes another's hide: worn clothes covering a body part, the field of
    /// view culling a whole person or item (systems/fov.md People, items, wall mounts), an item stored in a container, floor
    /// cover over underfloor objects, a gun's part that is out of the gun for a moment (a pistol's magazine mid-reload), a
    /// severed limb, a gibbed body, a baked hair mesh a style replaces, an item hidden in hand while it is worked into
    /// something, a short effect between showings (a petted pet's heart, a stream of liquid) and a body test automation
    /// keeps out of its pictures and one shut inside a disposal unit or riding its pipes, a crate or locker under parcel
    /// paper, a ghost another ghost's player chose not to see, and whichever of a door part's two meshes, skinned or still,
    /// is not the one to show, and a struck item while its squashed copy stands in for it. A renderer renders when no reason holds.
    /// <para>
    /// SS3D hides a NetworkObject's renderers only through here, never with <see cref="Renderer.enabled"/>: FishNet owns that
    /// on a host and writes it back when it shows an object again (contributor-scale debt D-16 and D-18).
    /// </para>
    /// </summary>
    public static class RendererHiding
    {
        [Flags]
        public enum Reason : ushort
        {
            CoveredByClothes = 1 << 0,
            OutOfSight = 1 << 1,
            Stored = 1 << 2,
            UnderfloorCover = 1 << 3,
            PartAway = 1 << 4,
            Severed = 1 << 5,
            Gibbed = 1 << 6,
            StyleOff = 1 << 7,
            InUse = 1 << 8,
            EffectIdle = 1 << 9,
            Staged = 1 << 10,
            Stowed = 1 << 11,
            Wrapped = 1 << 12,
            GhostHidden = 1 << 13,
            OtherMesh = 1 << 14,
            Squashed = 1 << 15,
        }

        /// <summary>The reasons that mean a body's mesh is gone, not just covered: blood and soot leave it out.</summary>
        public const Reason Gone = Reason.Severed | Reason.Gibbed | Reason.StyleOff;

        private const int PruneFrom = 4096;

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

            // Each time the table doubles, not on every call past a size: a big station hides more than that all round, and
            // walking them all made each call cost 0.2 ms, 20 ms as a room's items came into sight.
            if (current == 0 && Hidden.Count >= PruneFrom && Mathf.IsPowerOfTwo(Hidden.Count))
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
            Dead.Clear();
        }

        /// <summary>A round's renderers are destroyed with their objects, and nothing tells this map; drop them with the round.</summary>
        [SessionReset(StateScope.Round, ResetExpect.Clears, Reason = "renderers destroyed with their objects; the map only prunes itself as it doubles past 4096 entries")]
        private static int PruneRound()
        {
            int before = Hidden.Count;
            PruneDestroyed();
            return before - Hidden.Count;
        }

        // Play sessions without a domain reload must not inherit the last session's renderers.
        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            Hidden.Clear();
            return 0;
        }
    }
}
