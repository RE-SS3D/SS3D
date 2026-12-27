using System;
using System.Reflection;
using FishNet.Component.Transforming;
using FishNet.Object;
using FishNet.Serializing;
using FishNet.Transporting;
using NUnit.Framework;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The SS3D patch in FishNet's NetworkTransform: poses go out unreliably with only the axes that changed, so a client that
    /// misses one must still end up where the server has the object.
    /// </summary>
    public class NetworkTransformPoseTests
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        private GameObject _moved;
        private GameObject _deck;
        private NetworkTransform _mover;
        private NetworkTransform.TransformData _sent;
        private NetworkTransform.TransformData _seen;
        private PooledWriter _writer;
        private object _changedSinceReliable;

        [SetUp]
        public void SetUp()
        {
            _moved = new GameObject("moved");
            _deck = new GameObject("deck");
            _mover = _moved.AddComponent<NetworkTransform>();
            typeof(NetworkTransform).GetField("_cachedTransform", Hidden).SetValue(_mover, _moved.transform);
            NetworkObject networked = _moved.TryGetComponent(out NetworkObject own) ? own : _moved.AddComponent<NetworkObject>();
            typeof(NetworkBehaviour).GetField("_networkObjectCache", Hidden).SetValue(_mover, networked);
            _sent = new NetworkTransform.TransformData();
            _seen = new NetworkTransform.TransformData();
            _writer = WriterPool.Retrieve();
            _changedSinceReliable = Activator.CreateInstance(typeof(NetworkTransform).GetNestedType("ChangedDelta", Hidden));

            _moved.transform.position = new Vector3(1f, 0f, 1f);
            Send(arrives: true);
            Assert.That(Send(arrives: true), Is.EqualTo(Channel.Reliable));
        }

        [TearDown]
        public void TearDown()
        {
            WriterPool.Store(_writer);
            UnityEngine.Object.DestroyImmediate(_moved);
            UnityEngine.Object.DestroyImmediate(_deck);
        }

        [Test]
        public void AnAxisThatStoppedInALostPacket_IsRightOnceTheObjectSettles()
        {
            _moved.transform.position = new Vector3(2f, 0f, 5f);
            Send(arrives: false);
            _moved.transform.position = new Vector3(3f, 0f, 5f);
            Send(arrives: true);
            Assert.That(Send(arrives: true), Is.EqualTo(Channel.Reliable));

            AssertSeenWhereItIs();
        }

        [Test]
        public void AChangeOfParentInALostPacket_IsRightWithTheNextOne()
        {
            _mover.SetSynchronizeParent(true);
            _sent.ParentBehaviour = _deck.AddComponent<NetworkTransform>();
            _moved.transform.SetPositionAndRotation(new Vector3(2f, 0f, 5f), Quaternion.Euler(0f, 146f, 0f));
            Send(arrives: false);
            _moved.transform.position = new Vector3(3f, 0f, 5f);
            Assert.That(Send(arrives: true), Is.EqualTo(Channel.Unreliable));

            AssertSeenWhereItIs();
        }

        [Test]
        public void AReliablePoseOvertakenByANewerPacket_IsRepeatedInTheNext()
        {
            _moved.transform.SetPositionAndRotation(new Vector3(1f, 0f, 5f), Quaternion.Euler(0f, 146f, 0f));
            Send(arrives: false);
            Assert.That(Send(arrives: false), Is.EqualTo(Channel.Reliable), "it came too late, and the client drops it");
            _moved.transform.position = new Vector3(3f, 0f, 5f);
            Assert.That(Send(arrives: true), Is.EqualTo(Channel.Unreliable));

            AssertSeenWhereItIs();
        }

        [Test]
        public void APartThatTremblesWhereItLies_SendsNothing_AndATurnDoes()
        {
            _moved.transform.rotation = Quaternion.Euler(0f, 0.1f, 0f);
            Assert.That(Send(arrives: true), Is.Null);
            _moved.transform.rotation = Quaternion.Euler(0f, -0.1f, 0f);
            Assert.That(Send(arrives: true), Is.Null);

            _moved.transform.rotation = Quaternion.Euler(0f, 2f, 0f);
            Assert.That(Send(arrives: true), Is.EqualTo(Channel.Unreliable));
            Assert.That(Send(arrives: true), Is.EqualTo(Channel.Reliable));
            AssertSeenWhereItIs();
        }

        [Test]
        public void ASlowTurn_IsNeverMoreThanItsSensitivityBehind()
        {
            for (int i = 1; i <= 100; i++)
            {
                _moved.transform.rotation = Quaternion.Euler(0f, i * 0.1f, 0f);
                Send(arrives: true);
                // Half a degree, and what packing the rotation loses.
                Assert.That(Quaternion.Angle(_seen.Rotation, _moved.transform.rotation), Is.LessThan(0.8f), $"after {i} steps");
            }
        }

        private void AssertSeenWhereItIs()
        {
            Assert.That(Vector3.Distance(_seen.Position, _moved.transform.position), Is.LessThan(0.02f), $"seen at {_seen.Position}");
            Assert.That(Quaternion.Angle(_seen.Rotation, _moved.transform.rotation), Is.LessThan(1f));
        }

        private Channel? Send(bool arrives)
        {
            object[] written = { _sent, _changedSinceReliable, _writer, (byte)0, Channel.Unreliable };
            bool any = (bool)typeof(NetworkTransform).GetMethod("TryWriteServerChanged", Hidden).Invoke(_mover, written);
            _changedSinceReliable = written[1];
            if (!any)
                return null;

            if (arrives)
            {
                NetworkTransform.TransformData next = new();
                object full = Activator.CreateInstance(typeof(NetworkTransform).GetNestedType("ChangedFull", Hidden));
                typeof(NetworkTransform).GetMethod("DeserializePacket", Hidden).Invoke(_mover, new[] { _writer.GetArraySegment(), _seen, next, full });
                _seen = next;
            }

            return (Channel)written[4];
        }
    }
}
