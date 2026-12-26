using System.Collections.Generic;
using SS3D.Permissions;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>A value the console offers for an argument (<see cref="CommandParameter.Suggest(CommandValueSource)"/>).</summary>
    public readonly struct CommandValue
    {
        /// <param name="value">What is typed.</param>
        /// <param name="note">What it is, in a few words; null when the value says it.</param>
        /// <param name="icon">The console's icon for it (<c>con-icon--…</c> in DevConsole.uss).</param>
        public CommandValue(string value, string note = null, string icon = "list")
        {
            Value = value;
            Note = note;
            Icon = icon;
        }

        public string Value { get; }

        public string Note { get; }

        public string Icon { get; }
    }

    /// <summary>
    /// The values an argument can take now, best first, on the client that types it. <paramref name="role"/> is the local
    /// player's: leave out what only an admin should see. Nothing it leaves out is refused, so it can return few or none.
    /// </summary>
    public delegate IEnumerable<CommandValue> CommandValueSource(ServerRoleTypes role);

    /// <summary>
    /// <see cref="CommandValueSource"/> for an argument whose values hang on the ones typed <paramref name="before"/> it.
    /// </summary>
    public delegate IEnumerable<CommandValue> CommandValueSourceAfter(ServerRoleTypes role, IReadOnlyList<string> before);
}
