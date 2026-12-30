using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Admin.Inspector;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Prints what the admin inspector shows for a thing (Documents/architecture/2026-12_admin-inspector.md, Phase 1): a
    /// body as any target, or any spawned object by <c>#network id</c>. Headless servers and tests read it.
    /// </summary>
    public class InspectCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Params = new[]
        {
            P.Text("target").Suggest(CommandValues.Targets),
            P.Choice("tab", "overview", "fields", "log").Default("overview"),
        };

        public override string Name => "inspect";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Print what the admin inspector shows for a body, or any object by #id";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Params;
        public override string Example => "nearest fields";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            if (!SubSystems.TryGet(out AdminInspectorSubSystem inspector))
            {
                return CommandResult.Error("the admin inspector isn't running");
            }

            string token = args.Text("target");
            InspectTarget target;
            if (token.Length > 1 && token[0] == CommandResolver.ObjectIdPrefix && int.TryParse(token.Substring(1), out int objectId))
            {
                target = InspectTarget.ForObject(objectId);
            }
            else if (new CommandResolver().TryResolveTarget(token, context, out CommandTarget body, out string error))
            {
                target = InspectTarget.ForObject(body.Entity.NetworkObject.ObjectId);
            }
            else
            {
                return CommandResult.Error(error);
            }

            InspectTab tab = args.Text("tab") switch
            {
                "fields" => InspectTab.Fields,
                "log" => InspectTab.Log,
                _ => InspectTab.Overview,
            };

            return inspector.TryDescribe(target, tab, context.Ckey, out InspectSnapshot snapshot)
                ? CommandResult.Success(InspectText.Format(snapshot))
                : CommandResult.Error($"nothing spawned with network id {target.ObjectId}");
        }
    }
}
