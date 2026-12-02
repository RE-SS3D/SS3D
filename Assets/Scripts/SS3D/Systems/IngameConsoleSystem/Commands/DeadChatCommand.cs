using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Comms;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// A living admin's dead chat (observer.md §4): off the moment they take a living body, this turns it on (or off
    /// again) for the body they're playing. Ghosts, observers and admins who aren't playing read it anyway.
    /// </summary>
    public class DeadChatCommand : Command
    {
        public override string Name => "deadchat";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "Turn dead chat on or off while you're playing a living body (off with each new body)";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override string Example => "";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            if (!SubSystems.TryGet(out CommsSubSystem comms) || !comms.TryToggleAdminDeadChat(context.Connection, context.Ckey, out bool on))
            {
                return CommandResult.Error("You're not playing a living body, so you already read dead chat.");
            }

            return CommandResult.Success(on ? "Dead chat is on for this life." : "Dead chat is off.");
        }
    }
}
