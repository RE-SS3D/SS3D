using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Permissions;
using SS3D.Systems.IngameConsoleSystem;
using SS3D.Systems.IngameConsoleSystem.Commands;
using SS3D.Systems.Npc;

namespace EditorTests
{
    /// <summary>What the console suggests, accepts, colours and remembers, against fake commands.</summary>
    public class ConsoleLineTests
    {
        private static readonly IReadOnlyList<string> NothingRecent = Array.Empty<string>();

        private class Fake : Command
        {
            private readonly IReadOnlyList<CommandParameter> _parameters;

            public Fake(string name, ServerRoleTypes level = ServerRoleTypes.User, params CommandParameter[] parameters)
            {
                Name = name;
                AccessLevel = level;
                _parameters = parameters;
            }

            public override string Name { get; }
            public override CommandCategory Category => CommandCategory.Admin;
            public override string Description => "Does " + Name;
            public override ServerRoleTypes AccessLevel { get; }
            public override CommandType Type => CommandType.Server;
            public override IReadOnlyList<CommandParameter> Parameters => _parameters;
        }

        private sealed class Valve : Fake
        {
            private readonly Subcommand[] _modes =
            {
                new("open", "Open it", (_, _) => CommandResult.Success("open")),
                new("fill", "Fill it", (_, _) => CommandResult.Success("fill"), P.Choice("gas", "oxygen", "nitrogen"), P.Float("moles")),
            };

            public Valve() : base("valve")
            {
            }

            public override IReadOnlyList<Subcommand> Subcommands => _modes;
        }

        private static CommandParameter Things() => P.Text("thing").Suggest(_ => new[]
        {
            new CommandValue("OxygenTank", "Oxygen Tank"),
            new CommandValue("CanisterOxygen", "Canister Oxygen"),
            new CommandValue("Boxygen", "Boxygen"),
            new CommandValue("Change ID", "an access level"),
        });

        private static CommandRegistry Registry() => new(new Command[]
        {
            new Fake("heal", ServerRoleTypes.Administrator, P.Text("who"), P.Float("brute").Range(0, 1000).Default(0)),
            new Fake("hear"),
            new Fake("give", ServerRoleTypes.User, Things(), P.Int("times").Range(1, 5)),
            new Fake("say", ServerRoleTypes.User, P.Rest("words")),
            new Valve(),
        });

        private static CommandSuggestions Complete(string line, ServerRoleTypes role = ServerRoleTypes.Administrator, IReadOnlyList<string> recent = null) =>
            new CommandCompletion(Registry()).Complete(line, line.Length, role, recent ?? NothingRecent);

        private static CommandSuggestions CompleteOne(string name, CommandParameter parameter, string typed)
        {
            CommandRegistry registry = new(new Command[] { new Fake(name, ServerRoleTypes.User, parameter) });
            string line = $"{name} {typed}";
            return new CommandCompletion(registry).Complete(line, line.Length, ServerRoleTypes.User, NothingRecent);
        }

        private static IEnumerable<CommandValue> Named(params string[] values) => values.Select(value => new CommandValue(value));

        private static string[] Values(CommandSuggestions found) => found.Items.Select(item => item.Value).ToArray();

        private static CommandLineCheck Check(string line) => CommandLineCheck.Of(Registry(), line, ServerRoleTypes.Administrator);

        private static CommandWordKind[] Kinds(string line) => Check(line).Marks.Select(mark => mark.Kind).ToArray();

        [Test]
        public void Words_KeepTheirPlaceInTheLine()
        {
            List<CommandWord> words = CommandLine.Words("give  \"Change ID\" 2");
            Assert.AreEqual(new[] { "give", "Change ID", "2" }, words.Select(word => word.Text).ToArray());
            Assert.AreEqual((6, 17), (words[1].From, words[1].To));
        }

        [Test]
        public void Complete_EmptyLine_OffersNothing() => Assert.IsEmpty(Complete(string.Empty).Items);

        [Test]
        public void Complete_CommandNames_StartFirstThenAlphabetical() =>
            Assert.AreEqual(new[] { "heal", "hear", "help" }, Values(Complete("he")));

        [Test]
        public void Complete_CommandUsedLately_GoesFirst() =>
            Assert.AreEqual("hear", Values(Complete("he", recent: new[] { "hear" }))[0]);

        [Test]
        public void Complete_WholeNameTyped_GoesBeforeOneUsedLately()
        {
            CommandRegistry registry = new(new Command[] { new Fake("spawn"), new Fake("spawndummy") });
            CommandSuggestions found = new CommandCompletion(registry).Complete("spawn", 5, ServerRoleTypes.User, new[] { "spawndummy" });
            Assert.AreEqual(new[] { "spawn", "spawndummy" }, Values(found));
        }

        [Test]
        public void Complete_LeavesOutWhatTheRoleCannotRun() =>
            Assert.AreEqual(new[] { "hear", "help" }, Values(Complete("he", ServerRoleTypes.User)));

        [Test]
        public void Complete_WordInAName_BeatsLettersInsideOne() =>
            Assert.AreEqual(new[] { "OxygenTank", "CanisterOxygen", "Boxygen" }, Values(Complete("give oxy")));

        [Test]
        public void Complete_ValueTypedOut_OffersNothing() => Assert.IsEmpty(Complete("give OxygenTank").Items);

        [Test]
        public void Complete_ArgumentInTheWrongCase_OffersTheRightSpelling() =>
            Assert.AreEqual(new[] { "OxygenTank" }, Values(Complete("give oxygentank")), "the server tells them apart");

        [Test]
        public void Complete_TwoSpellings_TheOneTypedGoesFirst() =>
            Assert.AreEqual("bob", Values(CompleteOne("kill", P.Text("who").Suggest(_ => Named("Bob", "bob")), "bob"))[0]);

        [Test]
        public void Complete_BackOnAnArgument_ReadsItsValuesAgain()
        {
            List<CommandValue> online = Named("Ann").ToList();
            CommandCompletion completion = new(new CommandRegistry(new Command[] { new Fake("kill", ServerRoleTypes.User, P.Text("who").Suggest(_ => online)) }));
            string[] Offered(string line) => Values(completion.Complete(line, line.Length, ServerRoleTypes.User, NothingRecent));

            Assert.AreEqual(new[] { "Ann" }, Offered("kill "));
            online.Add(new CommandValue("Bob"));
            Assert.IsEmpty(Offered(string.Empty));
            Assert.AreEqual(new[] { "Ann", "Bob" }, Offered("kill "), "someone joined since");
        }

        [Test]
        public void Complete_ValuesThatHangOnTheArgumentBefore_FollowIt()
        {
            CommandParameter[] parameters = { P.Text("kind"), P.Text("value").Suggest((_, before) => Named(before[0] + "Value")) };
            CommandCompletion completion = new(new CommandRegistry(new Command[] { new Fake("set", ServerRoleTypes.User, parameters) }));
            string[] Offered(string line) => Values(completion.Complete(line, line.Length, ServerRoleTypes.User, NothingRecent));

            Assert.AreEqual(new[] { "gasValue" }, Offered("set gas "));
            Assert.AreEqual(new[] { "heatValue" }, Offered("set heat "), "as when an earlier line replaces this one");
        }

        [Test]
        public void Complete_CommandTheRoleCannotRun_OffersNoArguments()
        {
            CommandSuggestions found = Complete("heal ", ServerRoleTypes.User);
            Assert.IsNull(found.Command);
            Assert.IsEmpty(found.Items);
        }

        [Test]
        public void Complete_RealSpawnOfABody_OffersNoPlaceForIt()
        {
            CommandCompletion completion = new(new CommandRegistry(CommandRegistry.DiscoverCommands()));
            string line = $"spawn {EntityKinds.Person} ";
            CommandSuggestions found = completion.Complete(line, line.Length, ServerRoleTypes.ServerOwner, NothingRecent);
            Assert.IsNotNull(found.Parameter);
            Assert.IsEmpty(found.Items, "a body takes a count");
        }

        [Test]
        public void Complete_Modes_ThenTheirArguments()
        {
            CommandSuggestions modes = Complete("valve ");
            Assert.IsTrue(modes.PicksMode);
            Assert.AreEqual(new[] { "open", "fill" }, Values(modes));
            Assert.AreEqual(new[] { "oxygen", "nitrogen" }, Values(Complete("valve fill ")));
        }

        [Test]
        public void Complete_CaretInAnEarlierWord_SuggestsForThatWord()
        {
            CommandSuggestions found = new CommandCompletion(Registry()).Complete("give Box 2", 8, ServerRoleTypes.User, NothingRecent);
            Assert.AreEqual((5, 8), (found.From, found.To));
            Assert.AreEqual(new[] { "Boxygen" }, Values(found));
        }

        [TestCase("va", "valve ")]
        [TestCase("valve o", "valve open")]
        [TestCase("give Ch", "give \"Change ID\" ")]
        public void Accept_WritesTheValueReadyForTheNextOne(string line, string expected)
        {
            CommandSuggestions found = Complete(line);
            Assert.AreEqual(expected, CommandCompletion.Accept(line, found, found.Items[0], out int caret));
            Assert.AreEqual(expected.Length, caret);
        }

        [Test]
        public void Accept_InTheMiddle_KeepsTheRest()
        {
            CommandSuggestions found = new CommandCompletion(Registry()).Complete("give Box 2", 8, ServerRoleTypes.User, NothingRecent);
            Assert.AreEqual("give Boxygen 2", CommandCompletion.Accept("give Box 2", found, found.Items[0], out int caret));
            Assert.AreEqual("give Boxygen ".Length, caret);
        }

        [Test]
        public void Match_ScatteredLetters_NeedThreeCloseTogether()
        {
            Assert.IsTrue(CommandMatch.TryMatch("OxygenTank", "oxtk", out CommandMatch match));
            Assert.AreEqual(CommandMatch.Scattered, match.Rank);
            Assert.IsFalse(CommandMatch.TryMatch("OxygenTank", "ok", out _));
        }

        [Test]
        public void Check_SaysWhatEachWordIs()
        {
            Assert.AreEqual(new[] { CommandWordKind.Command, CommandWordKind.Item, CommandWordKind.Number }, Kinds("give OxygenTank 2"));
            Assert.AreEqual(new[] { CommandWordKind.Command, CommandWordKind.Command, CommandWordKind.Choice }, Kinds("valve fill oxygen"));
            Assert.AreEqual(new[] { CommandWordKind.Command, CommandWordKind.Text, CommandWordKind.Text }, Kinds("say two words"));
        }

        [TestCase("give OxygenTank 2")]
        [TestCase("heal someone")]
        [TestCase("valve open")]
        [TestCase("say two words")]
        [TestCase("help")]
        [TestCase("help valve open")]
        public void Check_LineThatCanWork_CanRun(string line) => Assert.IsTrue(Check(line).CanRun, line);

        [TestCase("nonsense")]
        [TestCase("give OxygenTank lots")]
        [TestCase("give OxygenTank 9")]
        [TestCase("valve shut")]
        [TestCase("valve open more")]
        public void Check_LineThatCannotWork_SaysWhy(string line)
        {
            CommandLineCheck check = Check(line);
            Assert.IsFalse(check.CanRun, line);
            Assert.IsNotEmpty(check.Error);
        }

        [Test]
        public void Check_CommandTheRoleCannotRun_SaysWhatItNeeds()
        {
            CommandLineCheck check = CommandLineCheck.Of(Registry(), "heal someone", ServerRoleTypes.User);
            Assert.IsFalse(check.CanRun);
            Assert.AreEqual("heal needs Administrator; you are User", check.Error);
        }

        [Test]
        public void Check_EveryRealExample_CanRun()
        {
            CommandRegistry registry = new(CommandRegistry.DiscoverCommands());
            IEnumerable<string> lines = registry.Commands.Where(command => command.Example != null)
                .Select(command => $"{command.Name} {command.Example}").Append("help round start");
            foreach (string line in lines)
            {
                CommandLineCheck check = CommandLineCheck.Of(registry, line, ServerRoleTypes.ServerOwner);
                Assert.IsTrue(check.CanRun, $"'{line}': {check.Error ?? check.Missing}");
            }
        }

        [TestCase("give", "thing, times")]
        [TestCase("give OxygenTank", "times")]
        [TestCase("valve", "open, fill")]
        public void Check_UnfinishedLine_SaysWhatIsMissing(string line, string missing)
        {
            CommandLineCheck check = Check(line);
            Assert.IsNull(check.Error);
            StringAssert.Contains(missing, check.Missing);
        }

        [Test]
        public void History_UpGoesBackAndDownBringsTheDraftBack()
        {
            ConsoleHistory history = new();
            history.Add("heal me");
            history.Add("give Boxygen 1");
            history.Add("heal nearest");

            Assert.IsTrue(history.TryStep(true, "heal", out string line));
            Assert.AreEqual("heal nearest", line);
            Assert.IsTrue(history.TryStep(true, line, out line));
            Assert.AreEqual("heal me", line, "only lines that start with the draft");
            Assert.IsFalse(history.TryStep(true, line, out _), "the oldest");
            Assert.IsTrue(history.TryStep(false, line, out line));
            Assert.IsTrue(history.TryStep(false, line, out line));
            Assert.AreEqual("heal", line);
            Assert.IsFalse(history.IsBack);
            Assert.AreEqual(new[] { "heal", "give" }, history.RecentCommands);
        }
    }
}
