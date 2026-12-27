using System.Collections.Generic;
using SS3D.Permissions;
using SS3D.Systems.Entities;
using SS3D.Systems.Npc;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>Turns a body, or the admin's own ghost, into another kind (<see cref="EntityKinds.ServerTransform"/>).</summary>
    public class TransformCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Params = new[]
        {
            P.Text("body").Suggest(CommandValues.Bodies),
            P.Target().Optional(),
        };

        public override string Name => "transform";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Turn yourself or the target into a human, creature or bot (human, carp, rat, ian...)";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override IReadOnlyList<CommandParameter> Parameters => Params;
        public override string Example => "carp me";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            if (!EntityKinds.TryFind(args.Text("body"), out string kind))
            {
                return CommandResult.Error(CommandResolver.NoSuchBody(args.Text("body")));
            }

            Entity body = args.Has("target") ? args.Target().Entity : context.CallerEntity;
            if (body == null)
            {
                return CommandResult.Error("you have no body or ghost to transform");
            }

            string who = args.Has("target") ? args.Target().DisplayName : "you";
            return EntityKinds.ServerTransform(body, kind, out string refusal) != null
                ? CommandResult.Success($"turned {who} into {EntityKinds.NameOf(kind)}")
                : CommandResult.Error(refusal);
        }
    }
}
