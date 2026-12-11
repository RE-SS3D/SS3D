using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Npc;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>Despawns every server-run creature, corpses too (npcs.md §7).</summary>
    public class ClearNpcsCommand : Command
    {
        public override string Name => "clearnpcs";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Remove every NPC, living or dead";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override string Example => "";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            int cleared = SubSystems.Get<NpcSubSystem>().ServerClearAll();
            return CommandResult.Success($"removed {cleared} NPCs");
        }
    }
}
