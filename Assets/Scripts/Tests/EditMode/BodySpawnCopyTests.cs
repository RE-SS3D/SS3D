using System.Collections.Generic;
using System.IO;
using FishNet.Serializing;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// A late joiner's copy of a body rides its spawn payload (<see cref="BodySpawnCopy"/>): what the server writes must
    /// come back whole, in order, once, and a payload the reader doesn't understand must not be half-applied.
    /// </summary>
    public sealed class BodySpawnCopyTests
    {
        [Test]
        public void Payload_SurvivesTheWire_InOrder_Once()
        {
            BodyMotionSample motion = new() { Tick = 77, RootPosition = new Vector3(1f, 0f, -2f), RootRotation = Quaternion.identity };
            RagdollPoseSnapshot pose = RagdollPoseSnapshot.WithBones(2);
            pose.Tick = 88;
            pose.Collapse = 3;
            pose.RootRotation = Quaternion.identity;
            pose.BoneRotations[0] = Quaternion.identity;
            pose.BoneRotations[1] = Quaternion.identity;

            PooledWriter writer = WriterPool.Retrieve();
            BodySpawnCopy.WriteEvent(writer, 1, 1000, 5);
            BodySpawnCopy.WriteMotion(writer, motion);
            BodySpawnCopy.WriteEvent(writer, 2, 2000, 6);
            BodySpawnCopy.WritePose(writer, pose);
            BodySpawnCopy.WriteEnd(writer);
            writer.WriteInt32(12345); // the next behaviour's payload: the copy must stop at its End
            Reader reader = new(writer.GetArraySegment(), null);

            BodySpawnCopy copy = new();
            copy.Read(reader);
            Assert.AreEqual(12345, reader.ReadInt32(), "the copy read past its End");
            writer.Store();

            List<(byte, uint, byte)> events = new();
            List<uint> motions = new();
            List<uint> poses = new();
            copy.Apply((kind, code, detail) => events.Add((kind, code, detail)), m => motions.Add(m.Tick), p => poses.Add(p.Tick));
            copy.Apply((kind, code, detail) => events.Add((kind, code, detail)), m => motions.Add(m.Tick), p => poses.Add(p.Tick));

            CollectionAssert.AreEqual(new[] { ((byte)1, 1000u, (byte)5), ((byte)2, 2000u, (byte)6) }, events);
            CollectionAssert.AreEqual(new[] { 77u }, motions);
            CollectionAssert.AreEqual(new[] { 88u }, poses);
        }

        [Test]
        public void EmptyPayload_AppliesNothing()
        {
            PooledWriter writer = WriterPool.Retrieve();
            BodySpawnCopy.WriteEnd(writer);
            Reader reader = new(writer.GetArraySegment(), null);
            BodySpawnCopy copy = new();
            copy.Read(reader);
            writer.Store();

            int applied = 0;
            copy.Apply((_, _, _) => applied++, _ => applied++, _ => applied++);
            Assert.AreEqual(0, applied);
        }

        [Test]
        public void UnknownTag_Throws()
        {
            PooledWriter writer = WriterPool.Retrieve();
            writer.WriteUInt8Unpacked(200);
            Reader reader = new(writer.GetArraySegment(), null);
            BodySpawnCopy copy = new();
            Assert.Throws<InvalidDataException>(() => copy.Read(reader));
            writer.Store();
        }
    }
}
