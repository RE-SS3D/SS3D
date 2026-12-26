using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Permissions;
using SS3D.Systems.IngameConsoleSystem.Commands;

namespace SS3D.Systems.IngameConsoleSystem
{
    /// <summary>One row of the console's list.</summary>
    public sealed class CommandSuggestion
    {
        internal CommandSuggestion(string value, string note, string icon, Command command = null, Subcommand mode = null)
        {
            Value = value;
            Note = note;
            Icon = icon;
            Command = command;
            Mode = mode;
        }

        /// <summary>What it types.</summary>
        public string Value { get; }

        public string Note { get; }

        public string Icon { get; }

        /// <summary>The command it names; null for a mode or an argument's value.</summary>
        public Command Command { get; }

        /// <summary>The mode it names, if it does.</summary>
        public Subcommand Mode { get; }

        /// <summary>How well it fits what was typed.</summary>
        public CommandMatch Match { get; internal set; }
    }

    /// <summary>How well typed letters name something.</summary>
    public readonly struct CommandMatch
    {
        /// <summary>It starts with them.</summary>
        public const int Start = 0;

        /// <summary>A word in it does (<c>tank</c> in <c>OxygenTank</c>).</summary>
        public const int WordStart = 1;

        /// <summary>They are somewhere in it.</summary>
        public const int Inside = 2;

        /// <summary>They are in it in order, close together (<c>oxtk</c>).</summary>
        public const int Scattered = 3;

        /// <summary>Fewer letters than this are in order in half of all names.</summary>
        private const int FewestScattered = 3;

        /// <summary>Scattered letters span at most this many times their count.</summary>
        private const int WidestScatter = 3;

        private CommandMatch(int rank, int[] letters)
        {
            Rank = rank;
            Letters = letters;
        }

        public int Rank { get; }

        /// <summary>Which letters of the name matched.</summary>
        public IReadOnlyList<int> Letters { get; }

        public static bool TryMatch(string name, string typed, out CommandMatch match)
        {
            if (string.IsNullOrEmpty(typed))
            {
                match = new CommandMatch(Start, Array.Empty<int>());
                return true;
            }

            if (name.StartsWith(typed, StringComparison.OrdinalIgnoreCase))
            {
                match = new CommandMatch(Start, Run(0, typed.Length));
                return true;
            }

            int inside = name.IndexOf(typed, StringComparison.OrdinalIgnoreCase);
            for (int i = inside; i >= 0; i = i + 1 < name.Length ? name.IndexOf(typed, i + 1, StringComparison.OrdinalIgnoreCase) : -1)
            {
                if (char.IsUpper(name[i]) || char.IsDigit(name[i]) || name[i - 1] is ' ' or '_' or '-')
                {
                    match = new CommandMatch(WordStart, Run(i, typed.Length));
                    return true;
                }
            }

            if (inside >= 0)
            {
                match = new CommandMatch(Inside, Run(inside, typed.Length));
                return true;
            }

            return TryScattered(name, typed, out match);
        }

        private static bool TryScattered(string name, string typed, out CommandMatch match)
        {
            match = default;
            if (typed.Length < FewestScattered)
            {
                return false;
            }

            int[] letters = new int[typed.Length];
            int from = 0;
            for (int i = 0; i < typed.Length; i++)
            {
                int at = from < name.Length ? name.IndexOf(typed[i].ToString(), from, StringComparison.OrdinalIgnoreCase) : -1;
                if (at < 0)
                {
                    return false;
                }

                letters[i] = at;
                from = at + 1;
            }

            match = new CommandMatch(Scattered, letters);
            return letters[^1] - letters[0] <= typed.Length * WidestScatter;
        }

        private static int[] Run(int from, int count) => Enumerable.Range(from, count).ToArray();
    }

    /// <summary>What fits at the caret (<see cref="CommandCompletion.Complete"/>).</summary>
    public sealed class CommandSuggestions
    {
        /// <summary>The letters of the line a suggestion replaces.</summary>
        public int From { get; internal set; }

        public int To { get; internal set; }

        /// <summary>What is typed of it so far, up to the caret.</summary>
        public string Typed { get; internal set; } = string.Empty;

        /// <summary>Best first.</summary>
        public IReadOnlyList<CommandSuggestion> Items { get; internal set; } = Array.Empty<CommandSuggestion>();

        /// <summary>The line's command, once its name is complete.</summary>
        public Command Command { get; internal set; }

        /// <summary>Its mode, once that is.</summary>
        public Subcommand Mode { get; internal set; }

        /// <summary>The caret is on the mode.</summary>
        public bool PicksMode { get; internal set; }

        /// <summary>The argument the caret is on; null on the command, its mode, or past the last argument.</summary>
        public CommandParameter Parameter { get; internal set; }

        /// <summary>What the line's arguments are; empty until its command, and its mode when it has them, are known.</summary>
        public IReadOnlyList<CommandParameter> Parameters
        {
            get
            {
                if (Mode != null)
                {
                    return Mode.Parameters;
                }

                return Command != null && !Command.HasSubcommands ? Command.Parameters : Array.Empty<CommandParameter>();
            }
        }
    }

    /// <summary>
    /// The console's suggestions: command names, modes, then the values each argument declares
    /// (<see cref="CommandParameter.Suggest(CommandValueSource)"/>). Plain C#, so it is tested without a scene. An argument's
    /// values are read once while the caret stays on it: players and creatures come and go.
    /// </summary>
    public sealed class CommandCompletion
    {
        private readonly CommandRegistry _registry;
        private readonly List<CommandValue> _values = new();
        private CommandParameter _valuesOf;
        private string[] _valuesAfter;

        public CommandCompletion(CommandRegistry registry)
        {
            _registry = registry;
        }

        /// <summary>Reads the values again, though the caret didn't leave the argument.</summary>
        public void Forget() => _valuesOf = null;

        /// <param name="line">What is typed.</param>
        /// <param name="caret">Where in it.</param>
        /// <param name="role">The local player's; commands it can't run aren't offered.</param>
        /// <param name="recent">Command names used lately, newest first: they go before others that fit as well.</param>
        public CommandSuggestions Complete(string line, int caret, ServerRoleTypes role, IReadOnlyList<string> recent)
        {
            List<CommandWord> words = CommandLine.Words(line);
            int index = words.FindIndex(word => caret >= word.From && caret <= word.To);
            bool onWord = index >= 0;
            if (!onWord)
            {
                index = words.Count(word => word.To < caret);
            }

            CommandSuggestions found = new()
            {
                From = onWord ? words[index].From : caret,
                To = onWord ? words[index].To : caret,
                Typed = onWord ? line.Substring(words[index].From, caret - words[index].From).Replace("\"", string.Empty) : string.Empty,
            };

            if (words.Count > 0 && _registry.TryGetOrHelp(words[0].Text, out Command command) && CommandRegistry.CanRun(command, role))
            {
                found.Command = command;
            }

            if (index == 0)
            {
                found.Items = found.Typed.Length > 0 ? Commands(found.Typed, role, recent) : found.Items;
            }
            else if (found.Command != null)
            {
                CompleteArgument(found, words, index - 1, role);
            }

            if (found.Parameter == null)
            {
                Forget();
            }

            if (IsTypedOut(found))
            {
                found.Items = Array.Empty<CommandSuggestion>();
            }

            return found;
        }

        /// <summary>The line with <paramref name="item"/> in it, ready for the next argument.</summary>
        public static string Accept(string line, CommandSuggestions found, CommandSuggestion item, out int caret)
        {
            string value = item.Value.Any(char.IsWhiteSpace) ? $"\"{item.Value}\"" : item.Value;
            string after = line.Substring(found.To);
            bool spaced = after.Length > 0 && char.IsWhiteSpace(after[0]);
            bool more = TakesMore(found, item);
            string before = line.Substring(0, found.From) + value + (more && !spaced ? " " : string.Empty);
            caret = before.Length + (more && spaced ? 1 : 0);
            return before + after;
        }

        private static bool TakesMore(CommandSuggestions found, CommandSuggestion item)
        {
            if (item.Command != null)
            {
                return item.Command.HasSubcommands || item.Command.Parameters.Count > 0;
            }

            if (item.Mode != null)
            {
                return item.Mode.Parameters.Count > 0;
            }

            return found.Parameter != null
                && (found.Parameter.Kind == ParameterKind.Rest || !ReferenceEquals(found.Parameters[^1], found.Parameter));
        }

        /// <summary>The icon of a command's category.</summary>
        internal static string IconOf(Command command) => command.Category switch
        {
            CommandCategory.Admin => "admin",
            CommandCategory.Session => "power",
            _ => "code",
        };

        private IReadOnlyList<CommandSuggestion> Commands(string typed, ServerRoleTypes role, IReadOnlyList<string> recent)
        {
            IEnumerable<CommandSuggestion> commands = _registry.CommandsAndHelp
                .Where(command => command.Category != CommandCategory.Test && CommandRegistry.CanRun(command, role))
                .Select(command => new CommandSuggestion(command.Name, command.Description, IconOf(command), command));
            return Fitting(commands, typed)
                .OrderBy(item => item.Match.Rank)
                .ThenBy(item => item.Value.Length > typed.Length) // the whole name typed: that one
                .ThenBy(item => Age(recent, item.Value))
                .ThenBy(item => item.Value, StringComparer.Ordinal)
                .ToList();
        }

        private void CompleteArgument(CommandSuggestions found, List<CommandWord> words, int index, ServerRoleTypes role)
        {
            Command command = found.Command;
            int first = 1;
            if (command.HasSubcommands)
            {
                if (index == 0)
                {
                    found.PicksMode = true;
                    found.Items = Ranked(command.Subcommands.Select(mode => new CommandSuggestion(mode.Name, mode.Description, IconOf(command), null, mode)), found.Typed);
                    return;
                }

                found.Mode = command.FindSubcommand(words[1].Text);
                index--;
                first++;
            }

            found.Parameter = CommandParameter.At(found.Parameters, index);
            if (found.Parameter != null)
            {
                string[] before = words.Skip(first).Take(index).Select(word => word.Text).ToArray();
                found.Items = Ranked(ValuesOf(found.Parameter, role, before).Select(value => new CommandSuggestion(value.Value, value.Note, value.Icon)), found.Typed);
            }
        }

        private List<CommandValue> ValuesOf(CommandParameter parameter, ServerRoleTypes role, string[] before)
        {
            if (!ReferenceEquals(_valuesOf, parameter) || !before.SequenceEqual(_valuesAfter))
            {
                _values.Clear();
                _values.AddRange(parameter.Suggestions(role, before).Where(value => !string.IsNullOrEmpty(value.Value)));
                _valuesOf = parameter;
                _valuesAfter = before;
            }

            return _values;
        }

        /// <summary>
        /// Best first, and what is typed to the letter before another spelling of it. Equals stay in the order they came, so
        /// you and the nearest person stay on top.
        /// </summary>
        private static IReadOnlyList<CommandSuggestion> Ranked(IEnumerable<CommandSuggestion> items, string typed) =>
            Fitting(items, typed).OrderBy(item => item.Match.Rank).ThenBy(item => item.Value != typed).ToList();

        private static IEnumerable<CommandSuggestion> Fitting(IEnumerable<CommandSuggestion> items, string typed)
        {
            foreach (CommandSuggestion item in items)
            {
                if (CommandMatch.TryMatch(item.Value, typed, out CommandMatch match))
                {
                    item.Match = match;
                    yield return item;
                }
            }
        }

        private static int Age(IReadOnlyList<string> recent, string name)
        {
            for (int i = 0; recent != null && i < recent.Count; i++)
            {
                if (recent[i] == name)
                {
                    return i;
                }
            }

            return int.MaxValue;
        }

        /// <summary>
        /// The word is whole and nothing longer starts with it: there is nothing left to offer. An argument is whole only in its
        /// own spelling: the server tells <c>bob</c> from <c>Bob</c>.
        /// </summary>
        private static bool IsTypedOut(CommandSuggestions found) =>
            found.Items.Count > 0 && found.Typed.Length > 0
            && string.Equals(found.Items[0].Value, found.Typed, found.Parameter != null ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase)
            && (found.Items.Count == 1 || !found.Items[1].Value.StartsWith(found.Typed, StringComparison.OrdinalIgnoreCase));
    }
}
