using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using SS3D.Permissions;

namespace SS3D.Tests.EditMode
{
    /// <summary>Who a ban matches, who may give one, and how it reads. Names are made up, addresses are the documentation ranges.</summary>
    public sealed class BanRulesTests
    {
        [TestCase("Ann", "ann_", true)]
        [TestCase("Ann", "A N N", true)]
        [TestCase("Ann", "Anne", false)]
        [TestCase("Žofie", "žofie!", true)]
        [TestCase("___", "___", true)]
        [TestCase("___", "...", false)]
        [TestCase("", "", false)]
        [TestCase(null, "  ", false)]
        [TestCase("Ann", "Ann\u3164", true)]
        public void SameName_IgnoresCaseAndSymbols(string a, string b, bool same) => Assert.AreEqual(same, BanRules.SameName(a, b));

        // Hindi and Thai write vowels as marks on a letter; Gothic is outside the basic range, two chars to a letter.
        [TestCase("\u0930\u093E\u092E", "\u0930\u094B\u092E", false)]
        [TestCase("\u0930\u093E\u092E", "_\u0930\u093E\u092E!", true)]
        [TestCase("\u0E01\u0E34\u0E19", "\u0E01\u0E31\u0E19", false)]
        [TestCase("\U00010330\U00010331", "\U00010330\U00010332", false)]
        [TestCase("\U00010330\U00010331", "\U00010330_\U00010331", true)]
        [TestCase("Ann\U00010330", "Ann", false)]
        [TestCase("Ren\u00E9", "Rene", false)]
        [TestCase("Ren\u00E9", "RENE\u0301", true)]
        [TestCase("Ann", "Ann\uFE0F", true)]
        [TestCase("Ann", "A\u034Fnn\U000E0100", true)]
        [TestCase("Ann", "Ann\uD800", true)]
        // A mark goes with what it sits on: the keycaps "#" and "*" differ in the symbol, and an accent on an underscore is no accent on Ann.
        [TestCase("#\uFE0F\u20E3", "*\uFE0F\u20E3", false)]
        [TestCase("#\uFE0F\u20E3", "#\uFE0F\u20E3", true)]
        [TestCase("Ann", "Ann_\u0301", true)]
        [TestCase("Ann", "\u0301Ann\u3164\u0301", true)]
        [TestCase("Rene\uFE0F\u0301", "Ren\u00E9", true)]
        [TestCase("\u09B0\u200D\u09CD\u09AF", "\u09B0\u09AF", false)]
        public void SameName_ReadsEveryScript_ButNothingUnseen(string a, string b, bool same) => Assert.AreEqual(same, BanRules.SameName(a, b));

        [TestCase("192.0.2.7", "192.0.2.7")]
        [TestCase("::ffff:192.0.2.7", "192.0.2.7")]
        [TestCase("2001:db8:1:2:3:4:5:6", "2001:db8:1:2::/64")]
        [TestCase("2001:db8:1:2::/64", "2001:db8:1:2::/64")]
        [TestCase("127.0.0.1", null)]
        [TestCase("10.0.0.4", null)]
        [TestCase("172.16.9.1", null)]
        [TestCase("192.168.1.20", null)]
        [TestCase("100.64.0.1", null)]
        [TestCase("169.254.0.1", null)]
        [TestCase("0.0.0.0", null)]
        [TestCase("::1", null)]
        [TestCase("fe80::1", null)]
        [TestCase("fd00::1", null)]
        [TestCase("localhost", null)]
        [TestCase("", null)]
        public void AddressKey_KeepsOnlyWhatTellsPeopleApart(string address, string expected) =>
            Assert.AreEqual(expected, BanRules.AddressKey(address));

        [Test]
        public void AddressToKeep_LeavesOutASharedOne()
        {
            Dictionary<string, string> connected = new() { ["Bob"] = "192.0.2.7", ["Cid"] = "192.0.2.8" };
            Assert.AreEqual("192.0.2.7", BanRules.AddressToKeep("bob", "192.0.2.7", connected), "their own connection isn't somebody else's");
            Assert.IsNull(BanRules.AddressToKeep("Dan", "192.0.2.8", connected), "Cid would be banned too");
            Assert.IsNull(BanRules.AddressToKeep("Dan", null, connected));
        }

        [TestCase("30m", 1800)]
        [TestCase("12h", 43200)]
        [TestCase("7D", 604800)]
        [TestCase(" 2w ", 1209600)]
        [TestCase("perm", 0)]
        public void Length_Reads(string text, long seconds)
        {
            Assert.IsTrue(BanRules.TryParseLength(text, out long read, out string error), error);
            Assert.AreEqual(seconds, read);
        }

        [TestCase("7")]
        [TestCase("d")]
        [TestCase("0d")]
        [TestCase("-1d")]
        [TestCase("1.5h")]
        [TestCase("7 days")]
        [TestCase("7y")]
        [TestCase("600w")]
        [TestCase("99999999999d")]
        [TestCase("")]
        [TestCase(null)]
        public void Length_RefusesWhatItWouldHaveToGuess(string text)
        {
            Assert.IsFalse(BanRules.TryParseLength(text, out _, out string error));
            Assert.IsNotEmpty(error);
        }

        [Test]
        public void MayActOn_OnlyDownTheRanks([Values] ServerRoleTypes actor, [Values] ServerRoleTypes target)
        {
            bool expected = actor >= ServerRoleTypes.Administrator && target < actor;
            Assert.AreEqual(expected, BanRules.MayActOn(actor, target, false, false, out string refusal));
            Assert.AreEqual(expected, refusal == null);
        }

        [Test]
        public void MayActOn_NeverYourselfOrTheHost()
        {
            Assert.IsFalse(BanRules.MayActOn(ServerRoleTypes.ServerOwner, ServerRoleTypes.None, true, false, out _));
            Assert.IsFalse(BanRules.MayActOn(ServerRoleTypes.ServerOwner, ServerRoleTypes.None, false, true, out _));
        }

        [Test]
        public void RoleOf_TakesTheHighestOfTheSameNames()
        {
            Dictionary<string, ServerRoleTypes> roles = new() { ["ann"] = ServerRoleTypes.User, ["Ann"] = ServerRoleTypes.ServerOwner };
            Assert.AreEqual(ServerRoleTypes.ServerOwner, BanRules.RoleOf("A.N.N", roles, isHere: false), "banning 'A.N.N' would lock Ann out");
            Assert.AreEqual(ServerRoleTypes.None, BanRules.RoleOf("Bob", roles, isHere: false));
        }

        [Test]
        public void SomeoneConnected_IsJudgedByTheirExactName()
        {
            Dictionary<string, ServerRoleTypes> roles = new() { ["Ann"] = ServerRoleTypes.ServerOwner };
            ServerRoleTypes role = BanRules.RoleOf("ann_", roles, isHere: true);
            Assert.AreEqual(ServerRoleTypes.None, role, "a name like the owner's isn't the owner");
            Assert.IsTrue(BanRules.MayActOn(ServerRoleTypes.ServerOwner, role, BanRules.IsMeant("Ann", "ann_", true), false, out _), "and the owner may ban them");
            Assert.AreEqual(ServerRoleTypes.ServerOwner, BanRules.RoleOf("Ann", roles, isHere: true));
            Assert.IsTrue(BanRules.IsMeant("Ann", "Ann", true));
        }

        [TestCase(null, true)]
        [TestCase("", true)]
        [TestCase(" ", true)]
        [TestCase(" \t\u200B ", true)]
        [TestCase("\u3164", true)]
        [TestCase("\u115F \uFFA0\u2800", true)]
        [TestCase("\U000E0041", true)]
        [TestCase("Bob", false)]
        [TestCase("Bob\u3164", false)]
        [TestCase("\U0001F600", false)]
        [TestCase("\uD55C", false)]
        [TestCase("_", false)]
        [TestCase("\u00C9", false)]
        public void IsBlank_IsANameWithNothingToSee(string ckey, bool blank) => Assert.AreEqual(blank, BanRules.IsBlank(ckey));

        [Test]
        public void RefusalText_SaysUntilWhenAndWhy()
        {
            const long now = 1767225600; // 2026-01-01 00:00 UTC
            Ban ban = new() { id = 12, ckey = "Bob", address = "192.0.2.7", reason = "spamming.", admin = "Ann", expiresAt = now + (7 * 86400) };
            string text = BanRules.RefusalText(ban, now);
            Assert.AreEqual("You are banned from this server until 2026-01-08 00:00 UTC (7 days left). Reason: spamming. Ban #12.", text);
            ban.expiresAt = 0;
            Assert.AreEqual("You are banned from this server. Reason: spamming. Ban #12.", BanRules.RefusalText(ban, now));
            StringAssert.DoesNotContain("192", BanRules.ListLine(ban, now));
            StringAssert.Contains("name and address", BanRules.ListLine(ban, now));
        }

        [Test]
        public void RefusalText_IsTheSameInEveryLanguage()
        {
            CultureInfo before = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
                StringAssert.Contains("2026-01-08 00:00 UTC", BanRules.RefusalText(new Ban { id = 1, ckey = "Bob", expiresAt = 1767830400 }, 1767225600));
            }
            finally
            {
                CultureInfo.CurrentCulture = before;
            }
        }

        [TestCase(60, "1 minute")]
        [TestCase(1800, "30 minutes")]
        [TestCase(43200, "12 hours")]
        [TestCase(604799, "7 days")]
        [TestCase(1, "1 minute")]
        public void Describe_ReadsNaturally(long seconds, string expected) => Assert.AreEqual(expected, BanRules.Describe(seconds));

        [Test]
        public void CleanReason_IsOneBoundedLine()
        {
            Assert.AreEqual("two lines", BanRules.CleanReason(" two\n  lines. "));
            Assert.AreEqual(BanRules.MaxReasonLength, BanRules.CleanReason(new string('x', 5000)).Length);
            Assert.AreEqual(string.Empty, BanRules.CleanReason(" . "));
        }
    }
}
