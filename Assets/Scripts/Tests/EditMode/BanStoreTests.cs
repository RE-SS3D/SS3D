using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.Permissions;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The ban file and the list over it, in a temporary folder: what survives a restart, a crash and a damaged file. A bad
    /// file may neither let everyone in without a word nor keep everyone out.
    /// </summary>
    public sealed class BanStoreTests
    {
        private const string Address = "192.0.2.7";

        private string _folder;
        private string _path;
        private long _now;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "ss3d-bans-" + Path.GetRandomFileName());
            _path = Path.Combine(_folder, "bans.jsonl");
            _now = 1000000;
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_folder))
            {
                Directory.Delete(_folder, true);
            }
        }

        private BanList Load() => new(new BanStore(_path), () => _now);

        private static Ban Add(BanList bans, string name, string address = null, long length = 0) =>
            bans.Add(name, address, "spamming", "Ann", length, 3, out _);

        [Test]
        public void ABanSurvivesARestart_WithEverythingItSays()
        {
            Ban made = Add(Load(), "Bob", Address, 600);
            BanList again = Load();
            Assert.IsNull(again.Problem);
            Ban read = again.InForce().Single();
            Assert.AreEqual((made.id, "Bob", Address, "spamming", "Ann", _now, _now + 600, 3),
                (read.id, read.ckey, read.address, read.reason, read.admin, read.bannedAt, read.expiresAt, read.round));
        }

        [Test]
        public void ABanMatchesTheNameOrTheAddress_AndNobodyElse()
        {
            BanList bans = Load();
            Add(bans, "Bob", Address);
            Assert.IsNotNull(bans.FindFor("BOB", "192.0.2.99"), "same name, another connection");
            Assert.IsNotNull(bans.FindFor("Rob", Address), "another name, same connection");
            Assert.IsNull(bans.FindFor("Rob", "192.0.2.99"));
            Assert.IsNull(bans.FindFor("Rob", "127.0.0.1"));
            Add(bans, "Cid");
            Assert.IsNull(bans.FindFor("Rob", null), "a ban with no address isn't a ban of everyone without one");
        }

        [Test]
        public void ABanEndsToTheSecond_AndItsAddressLeavesTheDisk()
        {
            BanList bans = Load();
            Add(bans, "Bob", Address, 600);
            _now += 599;
            Assert.IsNotNull(bans.FindFor("Bob", null));
            _now++;
            Assert.IsNull(bans.FindFor("Bob", null));
            foreach (string file in Directory.GetFiles(_folder))
            {
                StringAssert.DoesNotContain(Address, File.ReadAllText(file), Path.GetFileName(file));
            }
        }

        [Test]
        public void BanningAgainReplaces_AndNumbersAreNeverReused()
        {
            BanList bans = Load();
            Add(bans, "Bob");
            Assert.AreEqual(2, Add(bans, "bob_").id);
            Assert.AreEqual(1, bans.InForce().Count);
            Assert.AreEqual(2, bans.Lift("#2", out _).id);
            Assert.AreEqual(3, Add(Load(), "Cid").id, "after a restart with an empty list");
        }

        [Test]
        public void LiftTakesANameOrANumber()
        {
            BanList bans = Load();
            Add(bans, "Bob");
            Add(bans, "Cid");
            Assert.IsNull(bans.Lift("Dan", out _));
            Assert.IsNull(bans.Lift("#9", out _));
            Assert.AreEqual("Bob", bans.Lift("BOB", out _).ckey);
            Assert.AreEqual("Cid", bans.Lift("#2", out _).ckey);
            Assert.IsEmpty(Load().InForce());
        }

        [Test]
        public void NoFileYet_IsNoProblem()
        {
            BanList bans = Load();
            Assert.IsNull(bans.Problem);
            Assert.IsEmpty(bans.InForce());
            Assert.IsFalse(Directory.Exists(_folder), "reading writes nothing");
        }

        [Test]
        public void OneBadLine_LosesOneBan_AndTheFileIsKept()
        {
            BanList bans = Load();
            Add(bans, "Bob");
            Add(bans, "Cid");
            string[] lines = File.ReadAllLines(_path);
            lines[1] = lines[1].Substring(0, 20);
            File.WriteAllLines(_path, lines);

            BanList again = Load();
            StringAssert.Contains("1 line", again.Problem);
            Assert.AreEqual("Cid", again.InForce().Single().ckey);
            Add(again, "Dan");
            StringAssert.Contains(lines[1], File.ReadAllText(Directory.GetFiles(_folder, "bans.broken-*.jsonl").Single()));
            Assert.IsNull(Load().Problem, "the next save put it right");
        }

        [TestCase("")]
        [TestCase("\0\0\0\0")]
        [TestCase("{\"id\":1,\"ck")]
        public void AFileWithNothingReadable_FallsBackToTheBackup(string content)
        {
            Add(Load(), "Bob");
            File.WriteAllText(_path, content);
            BanList bans = Load();
            StringAssert.Contains("backup", bans.Problem);
            Assert.IsNotNull(bans.FindFor("Bob", null));
        }

        [Test]
        public void AMissingFile_FallsBackToTheBackup()
        {
            Add(Load(), "Bob");
            File.Delete(_path);
            BanList bans = Load();
            StringAssert.Contains("gone", bans.Problem);
            Assert.IsNotNull(bans.FindFor("Bob", null));
        }

        [Test]
        public void WithNothingReadableAnywhere_TheServerIsOpen_AndSaysSo()
        {
            Add(Load(), "Bob");
            File.WriteAllText(_path, "?");
            File.WriteAllText(_path + ".bak", "?");
            BanList bans = Load();
            StringAssert.Contains("nobody is banned", bans.Problem);
            Assert.IsNull(bans.FindFor("Bob", Address));
        }

        [TestCase("{}")]
        [TestCase("{\"ckey\":\" \",\"address\":\"\"}")]
        [TestCase("{\"ckey\":\"\",\"address\":\"127.0.0.1\"}")]
        [TestCase("{\"ckey\":\"\",\"address\":\"0.0.0.0/0\"}")]
        public void ALineThatNamesNobody_KeepsNobodyOut(string line)
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(_path, line);
            BanList bans = Load();
            Assert.IsNotNull(bans.Problem);
            Assert.IsNull(bans.FindFor("Bob", "127.0.0.1"));
            Assert.IsNull(bans.FindFor("Bob", Address));
        }

        [Test]
        public void ALineWrittenByHand_NeedsOnlyAName()
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(_path, "{\"ckey\":\"Bob\"}\n");
            BanList bans = Load();
            Assert.IsNull(bans.Problem);
            Assert.IsTrue(bans.FindFor("bob", null).IsPermanent);
            Assert.AreEqual(1, bans.InForce().Single().id);
        }

        [Test]
        public void ASaveThatFailsMidWay_LeavesTheOldList()
        {
            BanList bans = Load();
            Add(bans, "Bob");
            Directory.CreateDirectory(_path + ".tmp"); // The new list is written beside the old one, and here it can't be.
            bans.Add("Cid", null, "spamming", "Ann", 0, 0, out string error);
            Assert.IsNotNull(error);
            BanList again = Load();
            Assert.IsNull(again.Problem, "the file was never touched");
            Assert.AreEqual("Bob", again.InForce().Single().ckey);
        }

        [Test]
        public void ABackupThatCantBeWritten_DoesntMakeTheBanUnsaved()
        {
            Directory.CreateDirectory(_path + ".bak");
            Load().Add("Bob", null, "spamming", "Ann", 0, 0, out string error);
            Assert.IsNull(error);
            Assert.IsNotNull(Load().FindFor("Bob", null));
        }

        [Test]
        public void BanningAgainAfterARestart_KeepsTheAddress()
        {
            Add(Load(), "Bob", Address, 600);
            BanList again = Load();
            Assert.AreEqual(Address, again.LastAddress("bob_"));
            again.Remember("Bob", "192.168.1.4");
            Assert.AreEqual(Address, again.LastAddress("Bob"), "a home network's says nothing about them");
            again.Remember("Bob", "192.0.2.99");
            Assert.AreEqual("192.0.2.99", again.LastAddress("Bob"), "a newer one wins");
            _now += 600;
            Assert.IsNull(Load().LastAddress("Bob"), "and it goes with the ban");
        }

        [Test]
        public void OfTwoNamesAlike_ABanKeepsTheAddressOfTheOneItNames()
        {
            BanList bans = Load();
            bans.Remember("bob_", "192.0.2.8");
            bans.Remember("Bob", Address);
            Dictionary<string, string> here = new() { ["bob_"] = "192.0.2.8", ["Bob"] = Address };
            Assert.AreEqual("192.0.2.8", bans.AddressFor("bob_", here), "Bob came last, and it is not Bob who is banned");
            Assert.AreEqual(Address, bans.AddressFor("Bob", here));
            here["bob_"] = "192.168.1.4";
            Assert.IsNull(bans.AddressFor("bob_", here), "nothing of their own to keep, and still not Bob's");
            here.Clear();
            Assert.AreEqual(Address, bans.AddressFor("Bob", here), "someone who has left keeps the last one known");
        }

        [Test]
        public void AFailedSave_IsReported_AndTheBanStillHolds()
        {
            Directory.CreateDirectory(_path); // A folder where the file should be: nothing can be written there.
            BanList bans = Load();
            bans.Add("Bob", null, "spamming", "Ann", 0, 0, out string error);
            Assert.IsNotNull(error);
            Assert.IsNotNull(bans.FindFor("Bob", null));
        }

        [Test]
        public void TheLastAddressIsOnlyRemembered_NotSaved()
        {
            BanList bans = Load();
            bans.Remember("Bob", Address);
            Assert.AreEqual(Address, bans.LastAddress("BOB"));
            Assert.IsNull(Load().LastAddress("Bob"));
        }
    }
}
