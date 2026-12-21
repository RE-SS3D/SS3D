#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Networking;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// Gives the connect handshake the reagent registry's hash (<see cref="ReagentRegistry.ContentHash"/>), read from the
    /// network systems hub prefab, so a client and server whose registries index reagents differently refuse each other
    /// as a protocol mismatch does (2026-12_matter-model.md Decision 6). Read from the prefab, not the spawned hub, as a
    /// client connects before the hub is spawned on it.
    /// </summary>
    public static class ReagentContentHash
    {
        private static uint? Cached;

        private static ReagentRegistry CachedRegistry;

        /// <summary>The hub prefab's registry hash; 0 without one.</summary>
        public static uint Current => Cached ??= HubRegistry != null ? HubRegistry.ContentHash : 0u;

        /// <summary>The registry on the network systems hub prefab: the same asset the spawned hub's substances read.</summary>
        public static ReagentRegistry HubRegistry => CachedRegistry != null ? CachedRegistry : CachedRegistry = Read();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            Cached = null;
            CachedRegistry = null;
            ProtocolVersion.ContentHashSource = () => Current;
        }

        private static ReagentRegistry Read()
        {
            GameObject hub = Resources.Load<GameObject>(NetworkSystemsHub.ResourcesPrefabPath);
            SubstancesSubSystem substances = hub != null ? hub.GetComponentInChildren<SubstancesSubSystem>(true) : null;
            return substances != null ? substances.Registry : null;
        }
    }
}
