using SS3D.Systems.IngameConsoleSystem;
using SS3D.Systems.IngameConsoleSystem.Commands;
using UnityEngine.UIElements;

namespace SS3D.UI.DevConsole
{
    /// <summary>Under the line: the keys while it is empty, then the command's arguments with the one being typed lit.</summary>
    internal sealed class DevConsoleStrip
    {
        private const long ShakeMilliseconds = 60;

        private static readonly (string Key, string Does)[] Keys =
        {
            ("Tab", "complete"),
            ("↑", "earlier lines"),
            ("↓", "pick from the list"),
            ("Esc", "close"),
        };

        public DevConsoleStrip()
        {
            Root = DevConsoleParts.Box("con-strip");
        }

        public VisualElement Root { get; }

        /// <param name="found">What the caret is on.</param>
        /// <param name="error">What is wrong with the line; null when nothing is, or while it can still come right.</param>
        public void Show(CommandSuggestions found, string error)
        {
            Root.Clear();
            if (found.Command == null)
            {
                if (error != null)
                {
                    AddError(error);
                    return;
                }

                foreach ((string key, string does) in Keys)
                {
                    Root.Add(DevConsoleParts.Box("con-hint", DevConsoleParts.Key(key), DevConsoleParts.Text(does, "con-hint__does")));
                }

                return;
            }

            AddSignature(found);
            Root.Add(DevConsoleParts.Filler());
            if (error != null)
            {
                AddError(error);
                return;
            }

            string takes = found.Parameter != null ? Takes(found.Parameter) : null;
            Root.Add(DevConsoleParts.Text(takes ?? found.Mode?.Description ?? found.Command.Description, "con-strip__takes"));
        }

        /// <summary>A short nudge sideways: the line wasn't sent, and the reason is here.</summary>
        public void Shake()
        {
            Root.AddToClassList("con-strip--refused");
            Root.schedule.Execute(() => Root.RemoveFromClassList("con-strip--refused")).StartingIn(ShakeMilliseconds);
        }

        private void AddSignature(CommandSuggestions found)
        {
            string name = found.Mode != null ? $"{found.Command.Name} {found.Mode.Name}" : found.Command.Name;
            VisualElement signature = DevConsoleParts.Box("con-sig", DevConsoleParts.Text(name, "con-sig__name"));
            if (found.Command.HasSubcommands && found.Mode == null)
            {
                AddArgument(signature, DevConsoleList.Modes(found.Command), found.PicksMode, false);
            }

            foreach (CommandParameter parameter in found.Parameters)
            {
                AddArgument(signature, DevConsoleParts.Argument(parameter), ReferenceEquals(parameter, found.Parameter), parameter.IsOptional);
            }

            Root.Add(signature);
        }

        private static void AddArgument(VisualElement signature, string text, bool lit, bool optional)
        {
            Label label = DevConsoleParts.Text(text, "con-sig__arg");
            label.EnableInClassList("con-sig__arg--optional", optional);
            label.EnableInClassList("con-sig__arg--on", lit);
            signature.Add(label);
        }

        private void AddError(string error) =>
            Root.Add(DevConsoleParts.Box("con-strip__error", DevConsoleParts.Icon("warn"), DevConsoleParts.Text(error, "con-strip__reason")));

        private static string Takes(CommandParameter parameter)
        {
            if (parameter.RangeText != null)
            {
                return parameter.RangeText;
            }

            return parameter.Kind switch
            {
                ParameterKind.Target => "me, nearest, a player or a creature",
                ParameterKind.Item => "an item or a body",
                ParameterKind.Int => "a whole number",
                ParameterKind.Float => "a number",
                ParameterKind.Rest => "the rest of the line",
                ParameterKind.Text when !parameter.HasSuggestions => "text",
                _ => null,
            };
        }
    }
}
