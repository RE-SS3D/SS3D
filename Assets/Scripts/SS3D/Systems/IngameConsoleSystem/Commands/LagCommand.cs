using System.Collections.Generic;
using FishNet;
using SS3D.Networking;
using SS3D.Permissions;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Adds lag to this client's connection, to test the game at a given ping (<see cref="SimulatedLag"/>): <c>lag 150</c>,
    /// <c>lag 150 20 2</c> for ±20 ms of jitter and 2% loss, <c>lag 0</c> to stop. Bare <c>lag</c> says what is set. It lasts
    /// until the game closes and carries over to the next connection; a server or host ignores it.
    /// </summary>
    public class LagCommand : Command
    {
        private static readonly IReadOnlyList<CommandParameter> Declared = new[]
        {
            P.Int("ms").Range(0, SimulatedLag.MaxRoundTripMs).Optional(),
            P.Int("jitter").Range(0, SimulatedLag.MaxRoundTripMs).Default(0),
            P.Int("loss").Range(0, 100).Default(0),
        };

        public override string Name => "lag";
        public override CommandCategory Category => CommandCategory.Debug;
        public override string Description => "Add a round trip in ms to this client's connection, with optional jitter and % loss";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.User;
        public override CommandType Type => CommandType.Local;
        public override IReadOnlyList<CommandParameter> Parameters => Declared;
        public override string Example => "150 20 2";

        public override CommandResult Perform(CommandContext context, CommandArgs args)
        {
            if (!SimulatedLag.Available)
            {
                return CommandResult.Error("Simulated lag needs the editor or a development build.");
            }

            if (args.Has("ms"))
            {
                SimulatedLag.Set(args.Int("ms"), args.Int("jitter"), args.Int("loss"), InstanceFinder.NetworkManager);
            }

            bool server = InstanceFinder.NetworkManager != null && InstanceFinder.NetworkManager.IsServerStarted;
            string note = server && SimulatedLag.IsOn ? " (this is the server: it applies only when this game joins as a client)" : string.Empty;
            return CommandResult.Success($"Simulated lag: {SimulatedLag.Describe()}{note}");
        }
    }
}
