using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Entities;
using SS3D.Systems.Navigation;
using SS3D.Systems.Npc;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Spawns server-run creatures in front of the admin, alive or a ghost (npcs.md §7, admin-tools.md §5). Each lands on
    /// its own open tile near the spot; a spot in space works too, carp swim.
    /// </summary>
    public class SpawnNpcCommand : Command
    {
        private const float SpawnDistance = 2f;
        private const int MaxPerCall = 10;

        /// <summary>Tiles searched round the spot for open ones.</summary>
        private const int SearchRadius = 3;

        private static readonly IReadOnlyList<CommandParameter> Params = new[]
        {
            P.Text("type"),
            P.Int("count").Range(1, MaxPerCall).Default(1),
        };

        public override string Name => "spawnnpc";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Spawn server-run creatures (carp, rat, ian) in front of you";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Params;
        public override string Example => "carp 3";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            Entity entity = context.CallerEntity;
            if (entity == null)
            {
                return CommandResult.Error("you have no body or ghost to spawn in front of");
            }

            NpcCatalog catalog = NpcCatalog.Instance;
            string type = args.Text("type");
            if (catalog == null || !catalog.TryGet(type, out NpcActor prefab))
            {
                return CommandResult.Error($"no NPC called '{type}'");
            }

            NpcSubSystem npcs = SubSystems.Get<NpcSubSystem>();
            int wanted = args.Int("count");
            if (NpcSubSystem.CountsTowardCap(prefab.Profile))
            {
                wanted = Mathf.Min(wanted, NpcSubSystem.MaxLiving - NpcSubSystem.CountLiving());
            }

            if (wanted <= 0)
            {
                return CommandResult.Error($"there are already {NpcSubSystem.MaxLiving} living hostile NPCs; clearnpcs removes them");
            }

            Transform caller = entity.transform;
            Vector3 spot = caller.position + (Flat(caller.forward) * SpawnDistance);
            Quaternion facing = Quaternion.LookRotation(-Flat(caller.forward), Vector3.up);
            List<Vector2Int> cells = OpenCellsNear(npcs.Navigator, prefab.Profile.NavMode, spot, wanted);
            int spawned = 0;
            foreach (Vector2Int cell in cells)
            {
                // Each one picks its own look (a grey or a brown rat).
                catalog.TryGet(type, out NpcActor each);
                Vector3 position = new(cell.x, each.Profile.HoverHeight, cell.y);
                if (npcs.ServerSpawn(each, position, facing) != null)
                {
                    spawned++;
                }
            }

            return spawned > 0
                ? CommandResult.Success($"spawned {spawned} {prefab.Profile.DisplayName} near {spot}")
                : CommandResult.Error("no open tile in front of you");
        }

        private static List<Vector2Int> OpenCellsNear(NpcNavigator navigator, NavMode mode, Vector3 spot, int wanted)
        {
            List<Vector2Int> cells = new();
            Vector2Int centre = navigator.ToCell(spot);
            for (int radius = 0; radius <= SearchRadius && cells.Count < wanted; radius++)
            {
                for (int dx = -radius; dx <= radius && cells.Count < wanted; dx++)
                {
                    for (int dy = -radius; dy <= radius && cells.Count < wanted; dy++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != radius)
                        {
                            continue;
                        }

                        Vector2Int cell = centre + new Vector2Int(dx, dy);
                        if (navigator.IsPassableNow(mode, cell))
                        {
                            cells.Add(cell);
                        }
                    }
                }
            }

            return cells;
        }

        private static Vector3 Flat(Vector3 v)
        {
            Vector3 flat = new(v.x, 0f, v.z);
            return flat.sqrMagnitude > 0.0001f ? flat.normalized : Vector3.forward;
        }
    }
}
