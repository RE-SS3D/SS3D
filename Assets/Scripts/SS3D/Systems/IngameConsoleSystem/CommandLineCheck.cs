using System.Collections.Generic;
using System.Linq;
using SS3D.Permissions;
using SS3D.Systems.IngameConsoleSystem.Commands;

namespace SS3D.Systems.IngameConsoleSystem
{
    /// <summary>What a word of a console line is, for its colour.</summary>
    public enum CommandWordKind
    {
        /// <summary>A command's name, or its mode.</summary>
        Command,
        Target,
        Number,
        /// <summary>One of a fixed list.</summary>
        Choice,
        /// <summary>An item, or other text the game knows values for.</summary>
        Item,
        Text,
        /// <summary>It can't work as it stands.</summary>
        Bad,
    }

    public readonly struct CommandMark
    {
        public CommandMark(CommandWord word, CommandWordKind kind)
        {
            Word = word;
            Kind = kind;
        }

        public CommandWord Word { get; }

        public CommandWordKind Kind { get; }
    }

    /// <summary>
    /// A console line read against the declarations without running it: what each word is, the first thing wrong and what is
    /// still missing. Who a target or an item is stays the server's to judge, so an unknown one is no error here.
    /// </summary>
    public sealed class CommandLineCheck
    {
        private readonly List<CommandMark> _marks = new();
        private bool _ignoresExtraWords;

        private CommandLineCheck()
        {
        }

        public IReadOnlyList<CommandMark> Marks => _marks;

        /// <summary>What can't work, in the words the server would answer; null when nothing.</summary>
        public string Error { get; private set; }

        /// <summary>What has yet to be typed; null when nothing, or when there is an <see cref="Error"/>.</summary>
        public string Missing { get; private set; }

        public bool IsEmpty => _marks.Count == 0;

        /// <summary>Worth sending.</summary>
        public bool CanRun => !IsEmpty && Error == null && Missing == null;

        public static CommandLineCheck Of(CommandRegistry registry, string line, ServerRoleTypes role)
        {
            CommandLineCheck check = new();
            List<CommandWord> words = CommandLine.Words(line);
            if (words.Count > 0)
            {
                check.Read(registry, words, role);
            }

            return check;
        }

        private void Read(CommandRegistry registry, List<CommandWord> words, ServerRoleTypes role)
        {
            if (!registry.TryGetOrHelp(words[0].Text, out Command command))
            {
                Mark(words[0], CommandWordKind.Bad, registry.UnknownCommandText(words[0].Text, role));
                return;
            }

            if (!CommandRegistry.CanRun(command, role))
            {
                Mark(words[0], CommandWordKind.Bad, CommandRegistry.NeedsRoleText(command, role));
                return;
            }

            Mark(words[0], CommandWordKind.Command);
            _ignoresExtraWords = command is HelpCommand; // "help round start" explains round
            IReadOnlyList<CommandParameter> parameters = command.Parameters;
            int next = 1;
            if (command.HasSubcommands)
            {
                string modes = string.Join(", ", command.Subcommands.Select(mode => mode.Name));
                if (words.Count == 1)
                {
                    Missing = $"Needs one of {modes}";
                    return;
                }

                Subcommand subcommand = command.FindSubcommand(words[1].Text);
                if (subcommand == null)
                {
                    Mark(words[1], CommandWordKind.Bad, $"unknown {command.Name} mode '{words[1].Text}' (use {modes})");
                    return;
                }

                Mark(words[1], CommandWordKind.Command);
                parameters = subcommand.Parameters;
                next = 2;
            }

            for (int i = next; i < words.Count; i++)
            {
                ReadArgument(CommandParameter.At(parameters, i - next), words[i]);
            }

            string[] missing = parameters.Skip(words.Count - next).Where(parameter => !parameter.IsOptional).Select(parameter => parameter.Name).ToArray();
            if (Error == null && missing.Length > 0)
            {
                Missing = $"Needs {string.Join(", ", missing)}";
            }
        }

        private void ReadArgument(CommandParameter parameter, CommandWord word)
        {
            if (parameter == null && _ignoresExtraWords)
            {
                Mark(word, CommandWordKind.Text);
                return;
            }

            if (parameter == null)
            {
                Mark(word, CommandWordKind.Bad, $"too many arguments: '{word.Text}'");
                return;
            }

            bool parsedHere = parameter.Kind != ParameterKind.Target && parameter.Kind != ParameterKind.Item;
            if (parsedHere && !parameter.TryParse(word.Text, out _, out string error))
            {
                Mark(word, CommandWordKind.Bad, error);
                return;
            }

            Mark(word, KindOf(parameter));
        }

        private void Mark(CommandWord word, CommandWordKind kind, string error = null)
        {
            _marks.Add(new CommandMark(word, kind));
            Error ??= error;
        }

        private static CommandWordKind KindOf(CommandParameter parameter)
        {
            switch (parameter.Kind)
            {
                case ParameterKind.Target:
                    return CommandWordKind.Target;
                case ParameterKind.Int:
                case ParameterKind.Float:
                    return CommandWordKind.Number;
                case ParameterKind.Enum:
                case ParameterKind.Choice:
                    return CommandWordKind.Choice;
                case ParameterKind.Item:
                    return CommandWordKind.Item;
                case ParameterKind.Text when parameter.HasSuggestions:
                    return CommandWordKind.Item;
                default:
                    return CommandWordKind.Text;
            }
        }
    }
}
