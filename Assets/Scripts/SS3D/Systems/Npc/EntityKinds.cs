using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Systems.Navigation;
using UnityEngine;

namespace SS3D.Systems.Npc
{
    /// <summary>
    /// The bodies an admin can make by name (admin-tools.md §5): a person, and every creature and bot in the
    /// <see cref="NpcCatalog"/>. The console's <c>spawn</c> and <c>transform</c> and the admin inspector all go through here.
    /// </summary>
    public static class EntityKinds
    {
        public const string Person = "human";

        /// <summary>The most bodies one command or click makes.</summary>
        public const int MaxPerCall = 10;

        /// <summary>Tiles searched round a spot for open ones.</summary>
        private const int SearchRadius = 3;

        /// <summary>Every kind: what is typed, and the name shown.</summary>
        public static List<(string Id, string Name)> All()
        {
            List<(string Id, string Name)> kinds = new() { (Person, "Human") };
            if (NpcCatalog.Instance != null)
            {
                kinds.AddRange(NpcCatalog.Instance.PaletteCreatures);
            }

            return kinds;
        }

        /// <summary>
        /// The kind called <paramref name="name"/>: its id (<c>carp</c>) or its shown name, spaces or not (<c>space carp</c>,
        /// <c>spacecarp</c>), in any case.
        /// </summary>
        public static bool TryFind(string name, out string id) => TryFind(name, All(), out id);

        /// <summary><see cref="TryFind(string, out string)"/> among <paramref name="kinds"/>.</summary>
        public static bool TryFind(string name, IReadOnlyList<(string Id, string Name)> kinds, out string id)
        {
            string wanted = Squeezed(name);
            foreach ((string Id, string Name) kind in kinds)
            {
                if (wanted.Length > 0 && (Same(wanted, Squeezed(kind.Id)) || Same(wanted, Squeezed(kind.Name))))
                {
                    id = kind.Id;
                    return true;
                }
            }

            id = null;
            return false;
        }

        /// <summary>The name shown for <paramref name="id"/>.</summary>
        public static string NameOf(string id)
        {
            foreach ((string Id, string Name) kind in All())
            {
                if (Same(kind.Id, id))
                {
                    return kind.Name;
                }
            }

            return id;
        }

        /// <summary>
        /// Server: a new body of <paramref name="id"/>'s kind standing at <paramref name="floor"/>, with nobody in it: a creature
        /// goes about its business, a person stands there with a random look and a random job's clothes. Null when it can't
        /// be made; <paramref name="refusal"/> says why.
        /// </summary>
        public static Entity ServerSpawn(string id, Vector3 floor, Quaternion rotation, out string refusal)
        {
            refusal = null;
            Entity made;
            if (Same(id, Person))
            {
                made = SubSystems.Get<EntitySubSystem>().ServerSpawnRandomDummy(floor, rotation, out string _);
            }
            else if (NpcCatalog.Instance == null || !NpcCatalog.Instance.TryGet(id, out NpcActor prefab))
            {
                refusal = $"no body called '{id}'";
                return null;
            }
            else if (!NpcSubSystem.HasRoomFor(prefab.Profile))
            {
                refusal = $"there are already {NpcSubSystem.MaxLiving} living hostile NPCs; clearnpcs removes them";
                return null;
            }
            else
            {
                NpcActor npc = SubSystems.Get<NpcSubSystem>().ServerSpawn(prefab, floor + (Vector3.up * prefab.Profile.HoverHeight), rotation);
                made = npc != null ? npc.GetComponent<Entity>() : null;
            }

            refusal = made == null ? $"{NameOf(id)} couldn't be made" : null;
            return made;
        }

        /// <summary>
        /// Server: up to <paramref name="wanted"/> bodies of <paramref name="id"/>'s kind, each on its own open tile nearest
        /// <paramref name="spot"/>; for a swimmer, a tile of open space will do. Returns how many; <paramref name="refusal"/> says
        /// why there are none.
        /// </summary>
        public static int ServerSpawnNear(string id, Vector3 spot, Quaternion rotation, int wanted, out string refusal)
        {
            NavMode mode = NpcCatalog.Instance != null && NpcCatalog.Instance.TryGet(id, out NpcActor prefab)
                ? prefab.Profile.NavMode
                : NavMode.Walker;
            refusal = "no open tile there";
            int spawned = 0;
            foreach (Vector2Int cell in OpenCellsNear(mode, spot, Mathf.Clamp(wanted, 1, MaxPerCall)))
            {
                if (ServerSpawn(id, new Vector3(cell.x, 0f, cell.y), rotation, out string why) == null)
                {
                    refusal = why;
                    break;
                }

                spawned++;
            }

            refusal = spawned > 0 ? null : refusal;
            return spawned;
        }

        /// <summary>
        /// Server: turns <paramref name="body"/> into <paramref name="id"/>'s kind where it stands, or at <paramref name="floor"/>
        /// when given: whoever is in it goes along, what it carries stays on the floor, and the old body is gone (/tg/
        /// <c>wabbajack</c>). A ghost gets a body this way. A player turned into a person looks as in the lobby and wears their job.
        /// Null when it can't be done, and then nothing has changed; <paramref name="refusal"/> says why.
        /// </summary>
        public static Entity ServerTransform(Entity body, string id, out string refusal, Vector3? floor = null)
        {
            if (body == null || !body.IsSpawned || HumanGibbing.HasBurst(body.NetworkObject))
            {
                refusal = "it is already gone";
                return null;
            }

            Mind mind = body.Mind;
            string was = body.name;
            Vector3 stood = body.FeetPosition;
            Vector3 at = floor ?? new Vector3(stood.x, 0f, stood.z);
            Quaternion facing = Quaternion.Euler(0f, body.transform.eulerAngles.y, 0f);
            Entity made;
            if (mind != null && Same(id, Person))
            {
                refusal = null;
                made = SubSystems.Get<EntitySubSystem>().ServerSpawnPerson(mind, at, facing);
            }
            else
            {
                made = ServerSpawn(id, at, facing, out refusal);
                if (made != null && mind != null)
                {
                    SubSystems.Get<MindSubSystem>().ServerMove(mind, made);
                }
            }

            if (made == null)
            {
                return null;
            }

            Log.Information(made, "Turned {body} into {kind} at {position}", Logs.ServerOnly, was, id, at);

            // A ghost went when its player left it.
            if (body.IsSpawned && !body.IsGhost)
            {
                ServerRemove(body);
            }

            return made;
        }

        /// <summary>Whether <paramref name="npc"/> is a living one of <paramref name="id"/>'s kind, in any of its looks.</summary>
        public static bool IsLiving(NpcActor npc, string id) =>
            npc != null && npc.IsSpawned && !npc.IsDead && Same(npc.DisplayName, NameOf(id));

        private static void ServerRemove(Entity body)
        {
            if (body is CreatureBody creature)
            {
                NpcSubSystem.ServerDespawn(creature.Actor);
                return;
            }

            // Not this tick: a host's own client loses the new person's parts when an old one goes in the same tick.
            HumanGibbing.ServerRemoveQuietly(body.NetworkObject);
        }

        private static List<Vector2Int> OpenCellsNear(NavMode mode, Vector3 spot, int wanted)
        {
            List<Vector2Int> cells = new();
            NpcNavigator navigator = SubSystems.Get<NpcSubSystem>().Navigator;
            Vector2Int centre = navigator.ToCell(spot);
            for (int radius = 0; radius <= SearchRadius && cells.Count < wanted; radius++)
            {
                for (int dx = -radius; dx <= radius && cells.Count < wanted; dx++)
                {
                    for (int dy = -radius; dy <= radius && cells.Count < wanted; dy++)
                    {
                        Vector2Int cell = centre + new Vector2Int(dx, dy);
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) == radius && navigator.IsPassableNow(mode, cell))
                        {
                            cells.Add(cell);
                        }
                    }
                }
            }

            return cells;
        }

        private static string Squeezed(string name) => (name ?? string.Empty).Replace(" ", string.Empty);

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
