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

        private static readonly Dictionary<string, (Spawner Spawn, Func<bool> HasRoom)> Spawners = new();

        /// <summary><paramref name="hasRoom"/> says whether one more may be made; null, always.</summary>
        public static void Register(string name, Spawner spawner, Func<bool> hasRoom = null) => Spawners[name] = (spawner, hasRoom);

        public static bool Has(string name) => name != null && Spawners.ContainsKey(name);

        /// <summary>False only when there are too many of the thing already.</summary>
        public static bool HasRoom(string name) =>
            name == null || !Spawners.TryGetValue(name, out (Spawner Spawn, Func<bool> HasRoom) entry) || entry.HasRoom == null || entry.HasRoom();

        public static bool TrySpawn(string name, Vector3 position, float yawDegrees) =>
            Has(name) && Spawners[name].Spawn(position, yawDegrees);
    }
}
