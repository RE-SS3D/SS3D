using NUnit.Framework;
using SS3D.Networking;
using SS3D.Systems.Rounds;
using UnityEngine;

namespace EditorTests
{
    public class ProtocolVersionTests
    {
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
