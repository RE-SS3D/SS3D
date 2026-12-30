using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Localization.Fluent;

namespace EditorTests
{
    /// <summary>
    /// Unit tests formessage formatting, pluralization, selectors, attributes and many other settings.
    /// i think it would be helpful in future
    /// </summary>
    public class FluentBundleTests
    {
        private const string Source = @"
coins =
    { $count ->
        [one] { $count } coin
       *[other] { $count } coins
    }

player-joined =
    { $gender ->
        [male] He joined the game.
        [female] She joined the game.
       *[other] They joined the game.
    }

quest-status =
    { $completed ->
        [true] Quest Completed!
       *[false] Quest In Progress...
    }

start-button =
    .label = Start Game
    .tooltip = Begin a new adventure

score = Score: { NUMBER($points) }

plain-number = Value: { $value }
grouped-number = Value: { NUMBER($value) }
";

        [Test]
        public void PluralsUseLocaleRules()
        {
            FluentBundle bundle = CreateBundle();

            Assert.AreEqual("1 coin", Format(bundle, "coins", ("count", 1)));
            Assert.AreEqual("5 coins", Format(bundle, "coins", ("count", 5)));
        }

        [Test]
        public void RussianPluralCategories()
        {
            FluentBundle bundle = new("ru-RU");
            bundle.AddResource(@"
coins =
    { $count ->
        [one] { $count } монета
        [few] { $count } монеты
        [many] { $count } монет
       *[other] { $count } монет
    }
");

            Assert.AreEqual("1 монета", Format(bundle, "coins", ("count", 1)));
            Assert.AreEqual("2 монеты", Format(bundle, "coins", ("count", 2)));
            Assert.AreEqual("5 монет", Format(bundle, "coins", ("count", 5)));
            Assert.AreEqual("11 монет", Format(bundle, "coins", ("count", 11)));
            Assert.AreEqual("22 монеты", Format(bundle, "coins", ("count", 22)));
        }

        [Test]
        public void SelectMatchesStringAndBooleanVariants()
        {
            FluentBundle bundle = CreateBundle();

            Assert.AreEqual("She joined the game.", Format(bundle, "player-joined", ("gender", "female")));
            Assert.AreEqual("They joined the game.", Format(bundle, "player-joined", ("gender", "unknown")));
            Assert.AreEqual("Quest Completed!", Format(bundle, "quest-status", ("completed", true)));
            Assert.AreEqual("Quest In Progress...", Format(bundle, "quest-status", ("completed", false)));
        }

        [Test]
        public void AttributesAreFormattedIndependently()
        {
            FluentBundle bundle = CreateBundle();

            Assert.AreEqual("Start Game", bundle.FormatAttribute("start-button", "label"));
            Assert.AreEqual("Begin a new adventure", bundle.FormatAttribute("start-button", "tooltip"));
        }

        [Test]
        public void NumberFunctionFormatsWithLocaleSeparators()
        {
            FluentBundle bundle = CreateBundle();

            Assert.AreEqual("Score: 12,345", Format(bundle, "score", ("points", 12345)));
        }

        [Test]
        public void NumbersGroupOnlyInsideNumberFunction()
        {
            FluentBundle bundle = CreateBundle();

            Assert.AreEqual("Value: 4560", Format(bundle, "plain-number", ("value", 4560)));
            Assert.AreEqual("Value: 4,560", Format(bundle, "grouped-number", ("value", 4560)));
        }

        private static FluentBundle CreateBundle()
        {
            FluentBundle bundle = new("en");
            bundle.AddResource(Source);
            return bundle;
        }

        private static string Format(FluentBundle bundle, string id, params (string Name, object Value)[] arguments)
        {
            Dictionary<string, object> values = new();
            foreach ((string name, object value) in arguments)
            {
                values[name] = value;
            }

            return bundle.FormatMessage(id, values);
        }
    }
}
