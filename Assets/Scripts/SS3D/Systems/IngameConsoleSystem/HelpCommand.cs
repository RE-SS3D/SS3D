using System.Collections.Generic;
using System.Linq;
using SS3D.Permissions;
using SS3D.Systems.IngameConsoleSystem.Commands;

namespace SS3D.Systems.IngameConsoleSystem
{
    /// <summary>
    /// How <c>help</c> reads in the console's suggestions. <see cref="CommandRegistry.HelpAnswer"/> answers it, before any
    /// command is looked up, so this is never run (nor discovered: it isn't public).
    /// </summary>
    internal sealed class HelpCommand : Command
    {
        private readonly IReadOnlyList<CommandParameter> _parameters;

        public HelpCommand(CommandRegistry registry)
        {
            _parameters = new[]
            {
                P.Text("command").Optional().Suggest(role => registry.Commands
                    .Where(command => command.Category != CommandCategory.Test && CommandRegistry.CanRun(command, role))
                    .OrderBy(command => command.Name, System.StringComparer.Ordinal)
                    .Select(command => new CommandValue(command.Name, command.Description, CommandCompletion.IconOf(command)))),
            };
        }

        public override string Name => CommandRegistry.HelpCommandName;
        public override CommandCategory Category => CommandCategory.Session;
        public override string Description => "List the commands, or explain one";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.User;
        public override CommandType Type => CommandType.Local;
        public override IReadOnlyList<CommandParameter> Parameters => _parameters;
    }
}
