using System;
using SS3D.Core;
using SS3D.Permissions;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// A slash word players type in chat, for a system chat doesn't know (votes). It registers itself with
    /// <see cref="SceneRegistry{T}"/> on every peer, so a client knows the word is not speech.
    /// </summary>
    public interface IChatCommand
    {
        /// <summary>The word after the slash, in lower case.</summary>
        string Word { get; }

        /// <summary>Server: does it and returns the answer, which only the sender reads.</summary>
        /// <param name="text">What follows the word, as typed.</param>
        string Perform(string ckey, ServerRoleTypes role, string text);
    }

    /// <summary>The registered <see cref="IChatCommand"/>s, by what was typed. <c>/bug</c> is older and has its own <see cref="BugCommand"/>.</summary>
    public static class ChatCommands
    {
        public static bool IsCommand(string text) => TryFind(text, out _, out _);

        /// <summary>Server: runs the command <paramref name="text"/> is and answers the sender; false when it is ordinary chat.</summary>
        public static bool TryRun(string text, string ckey, ServerRoleTypes role, Action<string> answer)
        {
            if (!TryFind(text, out IChatCommand command, out string body))
            {
                return false;
            }

            answer(command.Perform(ckey, role, body.Trim()));
            return true;
        }

        private static bool TryFind(string text, out IChatCommand command, out string body)
        {
            command = null;
            if (!CommsComposePrefix.TrySplit(text, out string word, out body))
            {
                return false;
            }

            foreach (IChatCommand candidate in SceneRegistry<IChatCommand>.All)
            {
                if (candidate.Word == word)
                {
                    command = candidate;
                    return true;
                }
            }

            return false;
        }
    }
}
