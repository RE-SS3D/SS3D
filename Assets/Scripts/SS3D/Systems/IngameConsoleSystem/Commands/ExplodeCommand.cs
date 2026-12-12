using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Admin: gibs the target and sets off a blast on the tile it lay on, reaching only the tiles beside it, but hard
    /// enough there to break a reinforced wall: a body against the hull opens the room to space.
    /// </summary>
    public class ExplodeCommand : Command
    {
        // Force falls by the falloff a tile: the tiles beside take 170 (a reinforced wall holds 160, steel 100), the next
        // ring nothing. Floors don't take blast force.
        private const float Yield = 340f;
        private const float Falloff = 170f;

        private static readonly IReadOnlyList<CommandParameter> Params = new[] { P.Target() };

        public override string Name => "explode";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Gib the target in a blast that breaks the walls beside it";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Params;
        public override string Example => "nearest";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            CommandTarget target = args.Target();
            if (!HealthTargets.TryGetHealth(target, out HumanHealthController health, out CommandResult error))
            {
                return error;
            }

            return TryServerExplode(health, out string refusal)
                ? CommandResult.Success($"Exploded {target.DisplayName}")
                : CommandResult.Error($"Can't explode {target.DisplayName}: {refusal}");
        }

        /// <summary>Server: gibs <paramref name="health"/>'s body, then the blast on its tile. Also the performance run's.</summary>
        public static bool TryServerExplode(HumanHealthController health, out string refusal)
        {
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null || tiles.QueryService == null)
            {
                refusal = "the tile map isn't ready";
                return false;
            }

            if (!SubSystems.TryGet(out StructuralDamageSubSystem structural) || structural.Blast == null)
            {
                refusal = "blasts aren't ready";
                return false;
            }

            // Where the body lies: a knocked-down one's hips can be a tile away from its root.
            Vector3 position = health.TryGetComponent(out Ragdoll ragdoll) ? ragdoll.WindSamplePosition : health.transform.position;

            // The gib first: the blast's own damage could otherwise kill or break the body before it bursts.
            if (!HumanGibbing.TryServerGib(health, out refusal))
            {
                return false;
            }

            TileCoord epicenter = tiles.QueryService.WorldToTile(position, tiles.CurrentMap.MapId);
            structural.ResolveBlast(epicenter, Yield, Falloff);
            return true;
        }
    }
}
