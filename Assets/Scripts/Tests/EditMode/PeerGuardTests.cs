using System.Reflection;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Core.Behaviours;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The guards that replaced FishNet's [Server] and [Client] (SS3D0012): only the wrong side of a live session is refused.
    /// A bare IsServerInitialized throws on an object no session has set up, which most EditMode tests use.
    /// </summary>
    public sealed class PeerGuardTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private GameObject _root;
        private Guarded _guarded;

        private sealed class Guarded : NetworkBehaviour
        {
            public int Runs { get; private set; }

            public void ServerWork()
            {
                if (this.RefuseOnClient()) return;
                Runs++;
            }

            public void ClientWork()
            {
                if (this.RefuseOffClient()) return;
                Runs++;
            }
        }

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject(nameof(PeerGuardTests));
            _root.SetActive(false);
            _root.AddComponent<NetworkObject>();
            _guarded = _root.AddComponent<Guarded>();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_root);

        [Test]
        public void AnObjectNoSessionSetUp_RunsBothSides()
        {
            _guarded.ServerWork();
            _guarded.ClientWork();

            Assert.AreEqual(2, _guarded.Runs);
            Assert.IsFalse(PeerGuard.IsRemoteClient(), "no session is running");
        }

        [Test]
        public void ARemoteClientsCopy_RefusesServerWork_AndRunsClientWork()
        {
            Spawn(server: false, client: true);
            LogAssert.ignoreFailingMessages = true;

            _guarded.ServerWork();
            Assert.AreEqual(0, _guarded.Runs);

            _guarded.ClientWork();
            Assert.AreEqual(1, _guarded.Runs);
        }

        [Test]
        public void ADedicatedServersCopy_RunsServerWork_AndRefusesClientWork()
        {
            Spawn(server: true, client: false);
            LogAssert.ignoreFailingMessages = true;

            _guarded.ClientWork();
            Assert.AreEqual(0, _guarded.Runs);

            _guarded.ServerWork();
            Assert.AreEqual(1, _guarded.Runs);
        }

        [Test]
        public void AHostsCopy_RunsBothSides()
        {
            Spawn(server: true, client: true);

            _guarded.ServerWork();
            _guarded.ClientWork();

            Assert.AreEqual(2, _guarded.Runs);
        }

        /// <summary>Puts the object in the state FishNet leaves a spawned one in, without a session.</summary>
        private void Spawn(bool server, bool client)
        {
            NetworkObject networkObject = _root.GetComponent<NetworkObject>();
            Set(networkObject, nameof(NetworkObject.ObjectId), 7);
            Set(networkObject, "IsDeinitializing", false);
            Set(networkObject, nameof(NetworkObject.IsServerInitialized), server);
            Set(networkObject, nameof(NetworkObject.IsClientInitialized), client);
            typeof(NetworkBehaviour).GetField("_networkObjectCache", Members).SetValue(_guarded, networkObject);
            Assert.IsTrue(networkObject.IsSpawned, "the fake spawn took");
        }

        private static void Set(NetworkObject target, string property, object value) =>
            typeof(NetworkObject).GetProperty(property, Members).SetValue(target, value);
    }
}
