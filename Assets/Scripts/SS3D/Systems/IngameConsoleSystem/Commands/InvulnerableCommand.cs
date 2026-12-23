using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Entities;
using SS3D.Systems.Tile.MapEditor;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Makes your own player invulnerable or not: no damage, and open space walked on as the deck. The same flag as the
    /// map editor's Player Invincible setting and the editor toolbar's Invulnerable toggle (<see cref="EntityInvincibility"/>).
    /// </summary>
    public class InvulnerableCommand : Command
    {
        private const string Toggle = "toggle";

        private static readonly IReadOnlyList<CommandParameter> Declared = new[]
        {
            P.Choice("mode", Toggle, "on", "off").Default(Toggle),
        };

        public override string Name => "invulnerable";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Make yourself invulnerable or not: no damage, and you walk over open space";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Declared;
        public override string Example => "on";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            if (context.Connection == null)
            {
                return CommandResult.Error("Only a player can be made invulnerable.");
            }

            if (!SubSystems.TryGet(out MapEditorSubSystem editor))
            {
                return CommandResult.Error("This server has no map editor, which holds the setting.");
            }

            string mode = args.Text("mode");
            bool on = mode == Toggle ? !EntityInvincibility.IsServerClient(context.Connection.ClientId) : mode == "on";
            editor.ServerSetInvincible(context.Connection, on);
            return CommandResult.Success(on
                ? "You are invulnerable: no damage, and you walk over open space. You still float without gravity."
                : "You are no longer invulnerable.");
        }
    }
}
