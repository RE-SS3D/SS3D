using NUnit.Framework;
using SS3D.Permissions;
using System.Collections.Generic;

namespace SS3D.Tests.EditMode
{
    public sealed class AdminTokensTests
    {
        private static readonly IReadOnlyDictionary<string, string> Tokens =
            AdminTokens.Parse(new[] { "# admins", "", "owner  s3cret", "mod other" });

        [Test]
        public void RegularPlayers_AlwaysAdmitted()
        {
            Assert.IsTrue(AdminTokens.IsAdmitted(ServerRoleTypes.User, "anyone", null, true, Tokens, out _));
            Assert.IsTrue(AdminTokens.IsAdmitted(ServerRoleTypes.None, "owner", null, true, Tokens, out _));
        }

        [Test]
        public void AdminName_NeedsMatchingToken_WhenEnforced()
        {
            Assert.IsTrue(AdminTokens.IsAdmitted(ServerRoleTypes.ServerOwner, "owner", "s3cret", true, Tokens, out _));
            Assert.IsFalse(AdminTokens.IsAdmitted(ServerRoleTypes.ServerOwner, "owner", null, true, Tokens, out _));
            Assert.IsFalse(AdminTokens.IsAdmitted(ServerRoleTypes.ServerOwner, "owner", "s3cre", true, Tokens, out _));
            Assert.IsFalse(AdminTokens.IsAdmitted(ServerRoleTypes.Administrator, "mod", "s3cret", true, Tokens, out _));
        }

        [Test]
        public void AdminName_WithoutTokenLine_IsRejected_WhenEnforced()
        {
            Assert.IsFalse(AdminTokens.IsAdmitted(ServerRoleTypes.ServerOwner, "hostingUser", "x", true, Tokens, out string reason));
            StringAssert.Contains("hostingUser", reason);
        }

        // "own_er" would read as the owner, and no kick or ban could tell them apart.
        [TestCase("own_er", null, false)]
        [TestCase("OWNER", "wrong", false)]
        [TestCase("own_er", "other", false)]
        [TestCase("own_er", "s3cret", true)]
        [TestCase("owner", "s3cret", true)]
        [TestCase("owner", null, false)]
        [TestCase("owner_\u0301", null, false)]
        [TestCase("bo_b", null, true)]
        [TestCase("anyone", null, true)]
        public void ANameLikeAnAdmins_NeedsThatAdminsToken(string ckey, string token, bool admitted)
        {
            Dictionary<string, ServerRoleTypes> roles = new() { ["owner"] = ServerRoleTypes.ServerOwner, ["mod"] = ServerRoleTypes.Administrator, ["Bob"] = ServerRoleTypes.User };
            Assert.AreEqual(admitted, AdminTokens.IsAdmitted(roles, ckey, token, true, Tokens, out string reason));
            Assert.AreEqual(admitted, reason == null);
            Assert.IsTrue(AdminTokens.IsAdmitted(roles, ckey, token, false, Tokens, out _), "a LAN host with no tokens file asks nobody");
        }

        [TestCase("\u0930\u093E\u092E_", false)]
        [TestCase("\u0930\u094B\u092E", true)]
        public void ANameWithOtherVowelSigns_IsNotTheAdmins(string ckey, bool admitted)
        {
            Dictionary<string, ServerRoleTypes> roles = new() { ["\u0930\u093E\u092E"] = ServerRoleTypes.Administrator };
            Assert.AreEqual(admitted, AdminTokens.IsAdmitted(roles, ckey, null, true, Tokens, out _));
        }

        [Test]
        public void NotEnforced_KeepsLanBehaviour()
        {
            Assert.IsTrue(AdminTokens.IsAdmitted(ServerRoleTypes.ServerOwner, "hostingUser", null, false, Tokens, out _));
        }
    }
}
