using System;
using System.Collections.Generic;
using System.IO;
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
        [TestCase("VESPER?", true)]
        [TestCase("the air is bad", false)]
        [TestCase("main hall, said again", false)]
        [TestCase("AIR alarm", false)]
        public void ItsNameWakesIt(string text, bool expected) =>
            Assert.AreEqual(expected, new StationAiAttention("Vesper").IsAddressed(text));

        [Test]
        public void AConversationGoesOnWithoutItsName()
        {
            StationAiAttention attention = new("Vesper");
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
            StationAiAttention attention = new("Vesper");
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
            StationAiAttention attention = new("Vesper");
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
            StationAiAttention attention = new("Vesper");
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
            string text = brief.Write(StationAiCharacter.Vesper, new StationAiLaws().All, new[] { "General" },
                new[] { new StationAiCrewMember("Ana {laws}", "Doctor"), new StationAiCrewMember("Milo Finch", "Cook", false) });
            StringAssert.Contains("You are Vesper,", text);
            StringAssert.Contains("- Ana {laws}, Doctor", text, "a name isn't a placeholder");
            StringAssert.Contains("- Milo Finch, Cook (no voice link)", text);
            StringAssert.Contains("marked \"no voice link\"", text, "and it is told what that means");
            StringAssert.DoesNotContain("[[", text);
            foreach (string placeholder in new[] { "{name}", "{character}", "{channels}", "{manifest}", "{doors}", "{rooms}", "{cameras}" })
                StringAssert.DoesNotContain(placeholder, text);
            Assert.AreEqual(hasDoors, text.Contains("- Hallway to Medbay: everyone\n- Security to Armory: off limits"));
            Assert.AreEqual(hasDoors, text.Contains("unbolt"), "with no doors it isn't told how");
            Assert.AreEqual(!hasDoors, text.Contains("not connected to you"));
            Assert.AreEqual(hasCameras, text.Contains("speak out loud: Hallway.") && text.Contains("\"look\""));
            Assert.AreEqual(!hasCameras, text.Contains("You have no cameras"));
        }

        [Test]
        public void NobodyIsHeardUntilTheySayYes_AndAYesAfterANoWaitsForTheNextRound()
        {
            StationAiConsent consent = new();
            Assert.IsFalse(consent.MayHear("acc"));
            Assert.IsFalse(consent.Answer("acc", true, true), "a first yes counts at once, mid-round too");
            Assert.IsTrue(consent.MayHear("ACC"));
            Assert.IsTrue(consent.Answer("acc", false, true), "what it has of them has to go");
            Assert.IsFalse(consent.MayHear("acc"));
            consent.Answer("acc", true, true);
            Assert.IsFalse(consent.MayHear("acc"), "no plotting unheard and then asking for a door");
            consent.RoundEnded();
            Assert.IsTrue(consent.MayHear("acc"));
            consent.Answer("acc", false, false);
            consent.Answer("acc", true, false);
            Assert.IsTrue(consent.MayHear("acc"), "between rounds they may change their mind freely");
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

        [TestCase(null, false, true)]
        [TestCase(null, true, false)]
        [TestCase("off", false, false)]
        [TestCase("on", true, true)]
        public void AnAutomatedRunCallsNoService_UnlessToldTo(string switchValue, bool isAutomated, bool mayCall) =>
            Assert.AreEqual(mayCall, StationAiConfig.MayCall(switchValue, isAutomated));

        [Test]
        public void WithoutAKeyThereIsNoAi() => Assert.IsFalse(StationAiConfig.Parse(new[] { "# key=x", "key=" }, NoVariables).IsUsable);

        [Test]
        public void AKeyIsEnoughForTheUsualService()
        {
            StationAiConfig config = StationAiConfig.Parse(new[] { "key = abc" }, NoVariables);
            Assert.IsTrue(config.IsUsable, config.Problem);
            Assert.AreEqual(StationAiConfig.DefaultService, config.Service);
            Assert.AreEqual(StationAiConfig.DefaultModel, config.Model);
            Assert.AreEqual("https://api.deepseek.com/chat/completions", new Uri(config.Address, "chat/completions").ToString());
        }

        [Test]
        public void AnotherAddressIsNamedToPlayers()
        {
            Dictionary<string, string> variables = new()
            {
                [StationAiConfig.KeyVariable] = "abc", [StationAiConfig.AddressVariable] = "https://models.example.org/v1",
            };
            StationAiConfig config = StationAiConfig.Parse(new[] { "key=other", "model=big-one", "price-output=2.5" }, name => variables.GetValueOrDefault(name));
            Assert.AreEqual("models.example.org", config.Service);
            Assert.AreEqual("https://models.example.org/v1/chat/completions", new Uri(config.Address, "chat/completions").ToString());
            Assert.AreEqual(2.5, config.Prices.Output);
            Assert.AreEqual("big-one", config.Model);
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
            reply = ChatApiModel.Read("{\"choices\":[{\"finish_reason\":\"length\",\"message\":{\"content\":\"\"}}],"
                + "\"usage\":{\"prompt_tokens\":100,\"completion_tokens\":4000,\"completion_tokens_details\":{\"reasoning_tokens\":3990}}}");
            StringAssert.Contains("(length)", reply.Error);
            Assert.AreEqual((4000, 3990), (reply.Usage.Output, reply.Usage.Thinking), "thinking that led to nothing is billed too");
            Assert.IsTrue(ChatApiModel.Read("{\"error\":{\"message\":\"no\"}}").Failed);
        }

        [Test]
        public void EachRoundsCallsAreKept_UpToTwentyRounds()
        {
            string folder = Path.Combine(Path.GetTempPath(), "station-ai-" + Guid.NewGuid());
            string calls = Path.Combine(folder, "StationAiCalls");
            try
            {
                Directory.CreateDirectory(calls);
                for (int i = 0; i < StationAiRecord.RoundsKept; i++) File.WriteAllText(Path.Combine(calls, $"2020-01-{i + 1:00}T000000-R1.jsonl"), "{}");
                StationAiRecord record = new(7, folder);
                record.Write(new StationAiCallRecord { cause = "asked", situation = "two\nlines" });
                record.Write(new StationAiCallRecord { cause = "alarm" });
                string[] files = Directory.GetFiles(calls);
                Assert.AreEqual(StationAiRecord.RoundsKept, files.Length);
                Assert.IsFalse(File.Exists(Path.Combine(calls, "2020-01-01T000000-R1.jsonl")), "the oldest goes");
                string[] lines = File.ReadAllLines(files.Single(file => file.EndsWith("-R7.jsonl")));
                Assert.AreEqual(2, lines.Length, "a line for each call");
                Assert.AreEqual("two\nlines", UnityEngine.JsonUtility.FromJson<StationAiCallRecord>(lines[0]).situation);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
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
        public void TheAiIsOffUntilAnAdminTurnsItOn()
        {
            Assert.IsFalse(ServerSettings.Default.StationAi, "it costs money and sends chat to an outside service");
            Assert.IsTrue(ServerSettings.Default.WithRulesOf(new ServerSettings { StationAi = true }).StationAi, "saving the whole form keeps it");
        }

        [Test]
        public void TheDaysSpendingOutlastsARestart_AndStartsAfreshTheNextDay()
        {
            string file = null;
            DateTime now = new(2027, 1, 2, 23, 0, 0, DateTimeKind.Utc);
            StationAiDaySpending Started() => new(file, day => file = UnityEngine.JsonUtility.ToJson(day), () => now);
            StationAiDaySpending today = Started();
            today.Add(0.5);
            today.Add(0.25);
            Assert.AreEqual(0.75, today.Spent, 1e-9);
            Assert.AreEqual(0.75, Started().Spent, 1e-9, "after a restart");
            now = now.AddDays(-1);
            Assert.AreEqual(0.75, Started().Spent, 1e-9, "a clock set back gives nothing back");
            now = now.AddDays(1).AddHours(2);
            Assert.AreEqual(0, today.Spent, "a new day, while it runs");
            Assert.AreEqual(0, Started().Spent, "and at a start");

            file = "{\"day\": \"2027-01";
            Assert.Greater(Started().Spent, 1000, "a broken file counts as a day that is used up");
            now = now.AddDays(1);
            Assert.AreEqual(0, Started().Spent, "but only that day");
        }

        [Test]
        public void TheDaysCapIsTwoDollarsUnlessTheFileSaysOtherwise()
        {
            Assert.AreEqual(200, StationAiConfig.Parse(new[] { "key=abc", "cap-cents=20" }, NoVariables).DayCapCents);
            Assert.AreEqual(75, StationAiConfig.Parse(new[] { "key=abc", "cap-cents-day=75" }, NoVariables).DayCapCents);
        }

        [TestCase(null, 50)]
        [TestCase("20", 20)]
        [TestCase("0", 0)]
        [TestCase("-5", 50)]
        [TestCase("0.80", 50)]
        [TestCase("lots", 50)]
        public void TheCapIsInTheFile_FiftyCentsUnlessItSaysOtherwise(string cap, int cents) =>
            Assert.AreEqual(cents, StationAiConfig.Parse(new[] { "key=abc", cap == null ? "" : "cap-cents=" + cap }, NoVariables).CapCents);
    }
}
