using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Director;
using SS3D.Systems.Rounds;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>An admin's hand on the event director (event-director.md §7): what it is doing and why, and stopping it.</summary>
    public class DirectorCommand : Command
    {
        /// <summary>Lines <c>director log</c> shows.</summary>
        private const int LogLines = 20;

        private IReadOnlyList<Subcommand> _subcommands;

        public override string Name => "director";
        public override CommandCategory Category => CommandCategory.Admin;
        public override string Description => "See what station events are coming and why, stop or cancel them, or change the storyteller";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override string Example => "status";

        public override IReadOnlyList<Subcommand> Subcommands => _subcommands ??= new[]
        {
            Sub("status", "The wave, the tension and its parts, what is coming and what can't come now", (director, _, _) => CommandResult.Success(director.Describe())),
            Sub("log", $"The last {LogLines} decisions of this round", (director, _, _) => ShowLog(director)),
            Sub("pause", "Stop choosing events", (director, _, _) => Told(director.ServerSetPaused(true), "Director paused", "it isn't running, or is paused already")),
            Sub("resume", "Go on choosing events", (director, _, _) => Told(director.ServerSetPaused(false), "Director resumed", "it isn't paused")),
            Sub("cancel", "Stop the event that is about to start", (director, _, _) => Told(director.ServerCancel(), "Event cancelled", "no event is about to start")),
            Sub("start", "Start an event now", (director, _, args) => Start(director, args.Text("event")),
                P.Choice("event", StationEvents.All.Select(stationEvent => stationEvent.Id).ToArray())),
            Sub("storyteller", "Change the storyteller, from now on", (_, _, args) => SetStoryteller(args.Get<Storyteller>("name")),
                P.Enum<Storyteller>("name")),
            Sub("watch", "Be told in OOC chat what is coming, or stop being told",
                (director, context, _) => CommandResult.Success(director.ServerToggleWatch(context.Ckey)
                    ? "You are told what is coming" : "You are no longer told what is coming")),
        };

        private static Subcommand Sub(string name, string description,
            Func<DirectorSubSystem, CommandContext, CommandArgs, CommandResult> run, params CommandParameter[] parameters) =>
            new(name, description, (context, args) => SubSystems.TryGet(out DirectorSubSystem director)
                ? run(director, context, args) : CommandResult.Error("no event director is loaded"), parameters);

        private static CommandResult Told(bool done, string success, string refused) =>
            done ? CommandResult.Success(success) : CommandResult.Error(refused);

        private static CommandResult Start(DirectorSubSystem director, string id)
        {
            string refusal = director.ServerStart(id);
            return refusal == null ? CommandResult.Success($"Started {id}") : CommandResult.Error(refusal);
        }

        private static CommandResult ShowLog(DirectorSubSystem director)
        {
            if (director.Run == null)
            {
                return CommandResult.Success(director.Describe());
            }

            IReadOnlyList<string> lines = director.Run.Journal.Lines;
            return CommandResult.Success(string.Join("\n", lines.Skip(Math.Max(0, lines.Count - LogLines))));
        }

        private static CommandResult SetStoryteller(Storyteller storyteller)
        {
            if (!SubSystems.TryGet(out ServerSettingsService service))
            {
                return CommandResult.Error("no server settings are loaded");
            }

            EventDirectorSettings settings = service.Current.EventDirector;
            settings.Storyteller = storyteller;
            service.ServerSetEventDirector(settings);
            return CommandResult.Success($"{StorytellerText.NameOf(storyteller)}: {StorytellerText.Explain(storyteller)}");
        }
    }
}
