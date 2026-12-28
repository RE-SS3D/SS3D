using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.IngameConsoleSystem;
using SS3D.UI.DevConsole;
using UnityEngine.UIElements;

namespace EditorTests
{
    /// <summary>Which line of the console's log each answer lands on.</summary>
    public class DevConsoleLogTests
    {
        private static readonly IReadOnlyList<CommandMark> NoMarks = Array.Empty<CommandMark>();

        private static string[] Entries(DevConsoleLog log) =>
            log.Root.Query(className: "con-entry").ToList()
                .Select(entry => $"{entry.Q<Label>(className: "con-entry__line")?.text}: {entry.Q<Label>(className: "con-entry__text").text}")
                .ToArray();

        [Test]
        public void Answers_GoToTheirLinesInOrder_AndOneFromHereToTheLineBeforeIt()
        {
            DevConsoleLog log = new(new DevConsoleWords());
            log.AddLine("first", NoMarks, true);
            log.AddLine("here", NoMarks, false);
            log.AddAnswer("local");
            log.AddLine("second", NoMarks, true);
            log.AddAnswer("one");

            Assert.AreEqual(new[] { "first: one", "here: local", "second: …" }, Entries(log));
        }

        [Test]
        public void Clear_WhileAnswersAreComing_BringsEachLineBackWithItsOwn()
        {
            DevConsoleLog log = new(new DevConsoleWords());
            log.AddLine("first", NoMarks, true);
            log.AddLine("second", NoMarks, true);
            log.Clear();
            Assert.IsEmpty(Entries(log));

            log.AddLine("third", NoMarks, true);
            log.AddAnswer("one");
            log.AddAnswer("two");
            log.AddAnswer("three");

            Assert.AreEqual(new[] { "third: three", "first: one", "second: two" }, Entries(log));
        }
    }
}
