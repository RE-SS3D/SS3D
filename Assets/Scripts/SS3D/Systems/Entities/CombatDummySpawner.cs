using System.Collections.Generic;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Character;
using SS3D.Systems.Health;
using SS3D.Systems.Roles;
using UnityEngine;

namespace SS3D.Systems.Entities
{
    /// <summary>Server: spawns mindless humans for <see cref="EntitySubSystem"/>, server-owned, with no mind or loadout.</summary>
    internal static class CombatDummySpawner
    {
        private static readonly System.Random Looks = new();

        /// <summary>
        /// A dummy for combat and interaction testing, the same every time: no look set (bald, default skin), wearing the
        /// security jumpsuit, the armour test piece. Tests and automation use it; an admin's dummy is
        /// <see cref="SpawnRandom"/>.
        /// </summary>
        public static Entity Spawn(EntitySubSystem entities, IReadOnlyList<Entity> prefabs, Vector3 position, Quaternion rotation)
        {
            if (!TrySpawn(entities, prefabs, position, rotation, out Entity entity, out CombatDummyBootstrap bootstrap))
            {
                return null;
            }

            bootstrap.EquipArmorTestLoadout();
            Log.Information(entities, "Spawned combat dummy at {position}", Logs.ServerOnly, position);
            return entity;
        }

        /// <summary>
        /// A dummy that looks like a random crew member: a random look made the way the lobby makes a random character (none
        /// on a server without the lobby's catalog), dressed in a random job's clothes. Returns the job in
        /// <paramref name="job"/>, or null when none dressed it.
        /// </summary>
        public static Entity SpawnRandom(EntitySubSystem entities, IReadOnlyList<Entity> prefabs, Vector3 position,
            Quaternion rotation, out string job)
        {
            job = null;
            if (!TrySpawn(entities, prefabs, position, rotation, out Entity entity, out CombatDummyBootstrap _))
            {
                return null;
            }

            IHumanoidStyleSource styles = HumanoidStyleSource.Current;
            if (styles != null && entity is Human human)
            {
                human.SetAppearance(styles.RandomAppearance(Looks).Sanitized());
            }

            job = SubSystems.Get<RoleSubSystem>().ServerDressInRandomJob(entity);
            Log.Information(entities, "Spawned random dummy at {position} as {job}", Logs.ServerOnly, position, job);
            return entity;
        }

        private static bool TrySpawn(EntitySubSystem entities, IReadOnlyList<Entity> prefabs, Vector3 position,
            Quaternion rotation, out Entity entity, out CombatDummyBootstrap bootstrap)
        {
            entity = null;
            bootstrap = null;
            if (prefabs == null || prefabs.Count == 0)
            {
                Log.Error(entities, "No human prefab configured on EntitySubSystem", Logs.ServerOnly);
                return false;
            }

            entity = Object.Instantiate(prefabs[0], position, rotation);
            entities.ServerManager.Spawn(entity.NetworkObject);

            if (!entity.TryGetComponent(out bootstrap))
            {
                bootstrap = entity.gameObject.AddComponent<CombatDummyBootstrap>();
            }

            bootstrap.ConfigureAsDummy();
            return true;
        }
    }
}
