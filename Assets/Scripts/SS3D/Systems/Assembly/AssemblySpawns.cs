#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Assembly
{
    /// <summary>
    /// What an assembly can turn into that isn't an item, such as a bot. Whoever owns such a thing registers how to spawn it,
    /// so Assembly depends on none of them.
    /// </summary>
    public static class AssemblySpawns
    {
        /// <summary>Server: puts one at <paramref name="position"/> facing <paramref name="yawDegrees"/>. False: it didn't.</summary>
        public delegate bool Spawner(Vector3 position, float yawDegrees);

        private static readonly Dictionary<string, (Spawner Spawn, Func<string> Refusal)> Spawners = new();

        /// <summary>
        /// <paramref name="refusal"/> says why one more can't be made now (an <c>ActionMessageKeys</c> key), or null when it
        /// can; without it, it always can.
        /// </summary>
        public static void Register(string name, Spawner spawner, Func<string> refusal = null) => Spawners[name] = (spawner, refusal);

        public static bool Has(string name) => name != null && Spawners.ContainsKey(name);

        /// <summary>Why one more of the thing can't be made now, as its owner puts it; null when it can.</summary>
        public static string Refusal(string name) =>
            name != null && Spawners.TryGetValue(name, out (Spawner Spawn, Func<string> Refusal) entry) ? entry.Refusal?.Invoke() : null;

        public static bool TrySpawn(string name, Vector3 position, float yawDegrees) =>
            Has(name) && Spawners[name].Spawn(position, yawDegrees);
    }
}
