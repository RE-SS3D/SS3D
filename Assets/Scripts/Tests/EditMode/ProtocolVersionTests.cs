using NUnit.Framework;
using SS3D.Networking;
using SS3D.Systems.Rounds;
using UnityEngine;

namespace EditorTests
{
    public class ProtocolVersionTests
    {
        // The connect handshake (2026-12_matter-model.md Decision 28): same protocol and same registry hash, sent before the hello.
        [TestCase(0, true, 0x1234u, true, TestName = "Accepts_SameProtocolAndContent")]
        [TestCase(0, true, 0x9999u, false, TestName = "Accepts_RefusesOtherContent")]
        [TestCase(0, false, 0u, false, TestName = "Accepts_RefusesAClientThatSentNoContent")]
        [TestCase(-1, true, 0x1234u, false, TestName = "Accepts_RefusesAnOlderProtocol")]
        public void Accepts_TheHandshake(int protocolOffset, bool sentContent, uint content, bool accepted)
        {
            System.Func<uint> before = ProtocolVersion.ContentHashSource;
            try
            {
                ProtocolVersion.ContentHashSource = () => 0x1234u;
                Assert.AreEqual(accepted, ProtocolVersion.Accepts(ProtocolVersion.Current + protocolOffset, sentContent, content));
            }
            finally
            {
                ProtocolVersion.ContentHashSource = before;
            }
        }

        [Test]
        public void CountBumps_CountsCommitsWhoseTrailerSaysYes()
        {
            // git log prints one line per commit; commits without the trailer print an empty line.
            Assert.AreEqual(2, ProtocolVersion.CountBumps("yes\n\nYes\nno\n"));
            Assert.AreEqual(1, ProtocolVersion.CountBumps("true"));
        }

        [Test]
        public void CountBumps_CountsACommitOnceEvenWithTwoTrailers()
        {
            Assert.AreEqual(1, ProtocolVersion.CountBumps("yes, yes"));
        }

        [Test]
        public void CountBumps_IgnoresNothingAndUnknownValues()
        {
            Assert.AreEqual(0, ProtocolVersion.CountBumps(null));
            Assert.AreEqual(0, ProtocolVersion.CountBumps(""));
            Assert.AreEqual(0, ProtocolVersion.CountBumps("maybe\nminor"));
        }

        [Test]
        public void ReadBumps_ReadsTheFieldBuildInfoWrites()
        {
            string json = JsonUtility.ToJson(new BuildInfo.Data { version = "0.1.1-dev.2+007c4e9", protocolBumps = 3 });
            Assert.AreEqual(3, ProtocolVersion.ReadBumps(json));
        }

        [Test]
        public void ReadBumps_IsZeroWithoutBuildInfo()
        {
            Assert.AreEqual(0, ProtocolVersion.ReadBumps(null));
            Assert.AreEqual(0, ProtocolVersion.ReadBumps("not json"));
            Assert.AreEqual(0, ProtocolVersion.ReadBumps("{\"version\":\"0.1.0\"}"));
        }
    }
}
