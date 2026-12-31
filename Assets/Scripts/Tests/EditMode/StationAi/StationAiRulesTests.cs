using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Rounds;
using SS3D.Systems.StationAi;
using UnityEngine;

namespace EditorTests.StationAi
{
    /// <summary>The station AI's own rules, one at a time: what wakes it, its brief, its word check, its key file, the service's format.</summary>
    public class StationAiRulesTests
    {
        private static readonly Func<string, string> NoVariables = _ => null;

        [TestCase("AI, open the door", true)]
        [TestCase("hey ai", true)]
        [TestCase("A.I. hello", true)]
        [TestCase("MERIDIAN?", true)]
        [TestCase("the air is bad", false)]
        [TestCase("main hall, said again", false)]
        [TestCase("AIR alarm", false)]
        public void ItsNameWakesIt(string text, bool expected) =>
            Assert.AreEqual(expected, new StationAiAttention("Meridian").IsAddressed(text));

        [Test]
        public void AConversationGoesOnWithoutItsName()
        {
            StationAiAttention attention = new("Meridian");
            StationAiCaller ana = new("a", "Ana Reyes", "Medical");
            attention.Hear(ana, "AI?", 0);
            attention.Answered(attention.TakeReady(1, out _), "Medical", 2);

            Assert.IsFalse(attention.Hear(new StationAiCaller("b", "Tomas Beck", "Medical"), "and me?", 10), "someone else");
            Assert.IsFalse(attention.Hear(new StationAiCaller("a", "Ana Reyes", "General"), "thanks", 10), "another channel");
            Assert.IsTrue(attention.Hear(ana, "thanks", 2 + StationAiAttention.ConversationSeconds));
            Assert.IsFalse(attention.Hear(ana, "thanks", 3 + StationAiAttention.ConversationSeconds), "too long ago");
        }

        [Test]
        public void OnePersonCantKeepItBusy()
        {
            StationAiAttention attention = new("Meridian");
            StationAiCaller ana = new("a", "Ana Reyes", "Medical");
            int answered = 0;
            for (double now = 0; now < 59; now += 2)
            {
                attention.Hear(ana, "AI!", now);
                if (attention.TakeReady(now + 1, out _) != null) answered++;
            }

            Assert.AreEqual(StationAiAttention.AnswersPerPersonPerMinute, answered);
            Assert.IsTrue(attention.Hear(new StationAiCaller("b", "Milo Finch", "General"), "AI?", 59), "others still get through");
        }

        [Test]
        public void LinesThatComeTogetherAreAnsweredTogether()
        {
            StationAiAttention attention = new("Meridian");
            attention.Hear(new StationAiCaller("a", "Ana Reyes", "Medical"), "AI?", 0);
            attention.Hear(new StationAiCaller("a", "Ana Reyes", "Medical"), "AI!", 0.2);
            attention.Hear(new StationAiCaller("b", "Milo Finch", "General"), "AI?", 0.9);
            Assert.IsNull(attention.TakeReady(0.95, out _));
            Assert.AreEqual(2, attention.TakeReady(1, out _).Count, "each person once");
            Assert.IsNull(attention.TakeReady(3, out _));
        }

        [Test]
        public void AlarmsWakeIt_ButNotWithoutEnd()
        {
            StationAiAttention attention = new("Meridian");
            int woken = 0;
            for (int now = 0; now < 50; now += 2)
            {
                attention.Alarm(now);
                if (attention.TakeReady(now + 1, out bool hasAlarm) == null) continue;
                Assert.IsTrue(hasAlarm);
                woken++;
            }

            Assert.AreEqual(StationAiAttention.AlarmsPerMinute, woken);
            attention.Hear(new StationAiCaller("a", "Ana Reyes", "Medical"), "AI?", 50);
            Assert.AreEqual(1, attention.TakeReady(51, out _).Count, "people still get through");
        }

        [TestCase(true, true)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        [TestCase(false, false)]
        public void TheShippedBriefIsFilledIn(bool hasDoors, bool hasCameras)
        {
            StationAiKnownDoor[] doors = hasDoors
                ? new[] { new StationAiKnownDoor("Hallway to Medbay", "everyone", false, null), new StationAiKnownDoor("Security to Armory", "Security", true, null) }
                : new StationAiKnownDoor[0];
            StationAiBrief brief = new(Resources.Load<TextAsset>("StationAi/Brief").text, new[] { "Hallway", "Medbay" }, doors,
                hasCameras ? new[] { "Hallway" } : new string[0]);
            string text = brief.Write(StationAiCharacter.Meridian, new StationAiLaws().All, new[] { "General" },
                new[] { new StationAiCrewMember("Ana {laws}", "Doctor") });
            StringAssert.Contains("You are Meridian,", text);
            StringAssert.Contains("- Ana {laws}, Doctor", text, "a name isn't a placeholder");
            StringAssert.DoesNotContain("[[", text);
            foreach (string placeholder in new[] { "{name}", "{character}", "{channels}", "{manifest}", "{doors}", "{rooms}", "{cameras}" })
                StringAssert.DoesNotContain(placeholder, text);
            Assert.AreEqual(hasDoors, text.Contains("- Hallway to Medbay: everyone\n- Security to Armory: off limits"));
            Assert.AreEqual(hasDoors, text.Contains("unbolt"), "with no doors it isn't told how");
            Assert.AreEqual(!hasDoors, text.Contains("not connected to you"));
            Assert.AreEqual(hasCameras, text.Contains("Rooms with cameras: Hallway.") && text.Contains("\"look\""));
            Assert.AreEqual(!hasCameras, text.Contains("You have no cameras"));
        }

        [Test]
        public void TheShippedWordListIsRead()
        {
            StationAiWords words = new(Resources.Load<TextAsset>("StationAi/BlockedWords").text.Split('\n'));
            Assert.IsTrue(words.Allows("I have opened the raccoon's crate. Mind the spices!"));
            Assert.IsTrue(words.Allows("Slurs and accents are caught as well"), "remarks aren't words");
        }

        [TestCase("a badword here", false)]
        [TestCase("BADWORDS", false)]
        [TestCase("b4dw0rd", false)]
        [TestCase("bàdword!", false)]
        [TestCase("badwording", true)]
        [TestCase("Bad word", true)]
        [TestCase("", true)]
        public void BlockedWordsAreWholeWords(string text, bool allowed) =>
            Assert.AreEqual(allowed, new StationAiWords(new[] { "# remark", "badword" }).Allows(text));

        [Test]
        public void WithoutAKeyThereIsNoAi() => Assert.IsFalse(StationAiConfig.Parse(new[] { "# key=x", "key=" }, NoVariables).IsUsable);

        [Test]
        public void AKeyIsEnoughForDeepSeek()
        {
            StationAiConfig config = StationAiConfig.Parse(new[] { "key = abc" }, NoVariables);
            Assert.IsTrue(config.IsUsable, config.Problem);
            Assert.AreEqual("DeepSeek", config.Service);
            Assert.AreEqual("https://api.deepseek.com/chat/completions", new Uri(config.Address, "chat/completions").ToString());
        }

        [Test]
        public void AnotherAddressIsNamedToPlayers()
        {
            Dictionary<string, string> variables = new()
            {
                [StationAiConfig.KeyVariable] = "abc", [StationAiConfig.AddressVariable] = "https://models.example.org/v1",
            };
            StationAiConfig config = StationAiConfig.Parse(new[] { "key=other", "price-output=2.5" }, name => variables.GetValueOrDefault(name));
            Assert.AreEqual("models.example.org", config.Service);
            Assert.AreEqual("https://models.example.org/v1/chat/completions", new Uri(config.Address, "chat/completions").ToString());
            Assert.AreEqual(2.5, config.Prices.Output);
        }

        [TestCase("http://models.example.org", false)]
        [TestCase("http://localhost:11434/v1", true)]
        [TestCase("nonsense", false)]
        public void TheKeyNeverTravelsInTheClear(string address, bool usable) =>
            Assert.AreEqual(usable, StationAiConfig.Parse(new[] { "key=abc", "address=" + address }, NoVariables).IsUsable);

        [Test]
        public void ARequestIsWrittenAsTheServiceReadsIt()
        {
            StationAiRequest request = new("m", "the \"brief\"", "the\nsituation", 10);
            string deepSeek = ChatApiModel.Body(request, new Uri("https://api.deepseek.com/"));
            StringAssert.Contains("\"model\":\"m\"", deepSeek);
            StringAssert.Contains("{\"role\":\"system\",\"content\":\"the \\\"brief\\\"\"}", deepSeek);
            StringAssert.Contains("\"response_format\":{\"type\":\"json_object\"}", deepSeek);
            StringAssert.Contains("\"thinking\":{\"type\":\"enabled\"}", deepSeek);
            StringAssert.DoesNotContain("thinking", ChatApiModel.Body(request, new Uri("https://models.example.org/")));
        }

        [Test]
        public void AReplyReportsItsTokens()
        {
            StationAiReply reply = ChatApiModel.Read("{\"id\":\"x\",\"choices\":[{\"index\":0,\"message\":{\"role\":\"assistant\",\"content\":\"{}\"}}],"
                + "\"usage\":{\"prompt_tokens\":100,\"completion_tokens\":20,\"prompt_cache_hit_tokens\":80}}");
            Assert.IsFalse(reply.Failed);
            Assert.AreEqual((80, 20, 20), (reply.Usage.CachedInput, reply.Usage.FreshInput, reply.Usage.Output));
            Assert.IsTrue(ChatApiModel.Read("<html>").Failed);
            Assert.IsTrue(ChatApiModel.Read("{\"error\":{\"message\":\"no\"}}").Failed);
        }

        [Test]
        public void AFencedAnswerIsRead()
        {
            Assert.IsTrue(StationAiAnswer.TryParse("```json\n" + ScriptedModel.Answer(("General", "Yes.")) + "\n```", out StationAiAnswer answer));
            Assert.AreEqual("Yes.", answer.Lines.Single().Text);
            Assert.IsTrue(StationAiAnswer.TryParse("{\"why\": \"nobody asked\", \"say\": []}", out answer));
            Assert.AreEqual(0, answer.Lines.Count);
            Assert.IsFalse(StationAiAnswer.TryParse("{\"say\": [", out _));
        }

        [Test]
        public void TheSettingsAreOffAndCleanedUp()
        {
            Assert.IsFalse(ServerSettings.Default.StationAi, "it costs money and sends chat to an outside service");
            ServerSettings old = ServerSettings.Default.WithStationAiOf(new ServerSettings { StationAi = true });
            Assert.IsTrue(old.StationAi);
            Assert.AreEqual(ServerSettings.DefaultStationAiModel, old.StationAiModel);
            Assert.AreEqual(ServerSettings.DefaultStationAiCapCents, old.StationAiCapCents);
            Assert.AreEqual(ServerSettings.MaxStationAiCapCents,
                ServerSettings.Default.WithStationAiOf(new ServerSettings { StationAiCapCents = int.MaxValue }).StationAiCapCents);
            Assert.IsTrue(ServerSettings.Default.WithRulesOf(old).StationAi, "saving the whole form keeps it");
        }
    }
}
