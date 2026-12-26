using SS3D.Permissions;
using SS3D.Systems.Entities;
using SS3D.Systems.IngameConsoleSystem.Commands.ItemCommands;
using SS3D.Systems.Npc;
using System.Collections.Generic;
using System.Globalization;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Spawns server-run creatures in front of the admin, alive or a ghost (npcs.md §7, admin-tools.md §5), as
    /// <see cref="SpawnCommand"/> does; people it doesn't know.
    /// </summary>
    public class SpawnNpcCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Params = new[]
        {
            P.Text("type").Suggest(CommandValues.Creatures),
            P.Int("count").Range(1, EntityKinds.MaxPerCall).Default(1),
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

            string type = args.Text("type");
            if (NpcCatalog.Instance == null || !NpcCatalog.Instance.TryGet(type, out NpcActor _))
            {
                return CommandResult.Error($"no NPC called '{type}'");
            }

            return SpawnCommand.SpawnBodies(entity, type, args.Int("count").ToString(CultureInfo.InvariantCulture));
        }
    }
}
