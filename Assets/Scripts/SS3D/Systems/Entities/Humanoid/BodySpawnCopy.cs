using System.Collections.Generic;
using FishNet.Serializing;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// A late joiner's copy of a body's current state: its events, newest motion and ragdoll pose, written into the body's
    /// spawn (<see cref="BodyTimeline"/>'s <c>WritePayload</c>) and applied once the body has started on the joiner
    /// (<c>OnStartClient</c>). FishNet 4 drops an RPC that arrives beside the spawn it needs, so the copy can't follow the spawn
    /// as RPCs. Every payload ends with <see cref="End"/>, so a reader always knows where it stops.
    /// </summary>
    internal sealed class BodySpawnCopy
    {
        private const byte End = 0;
        private const byte EventTag = 1;
        private const byte MotionTag = 2;
        private const byte PoseTag = 3;

        private readonly List<(byte Kind, uint Code, byte Detail)> _events = new();
        private BodyMotionSample? _motion;
        private RagdollPoseSnapshot? _pose;

        public static void WriteEvent(Writer writer, byte kind, uint code, byte detail)
        {
            writer.WriteUInt8Unpacked(EventTag);
            writer.WriteUInt8Unpacked(kind);
            writer.WriteUInt32(code);
            writer.WriteUInt8Unpacked(detail);
        }

        public static void WriteMotion(Writer writer, BodyMotionSample sample)
        {
            writer.WriteUInt8Unpacked(MotionTag);
            writer.WriteBodyMotionSample(sample);
        }

        public static void WritePose(Writer writer, RagdollPoseSnapshot snapshot)
        {
            writer.WriteUInt8Unpacked(PoseTag);
            writer.WriteRagdollPoseSnapshot(snapshot);
        }

        public static void WriteEnd(Writer writer) => writer.WriteUInt8Unpacked(End);

        /// <summary>Reads a payload up to its <see cref="End"/>, replacing what an earlier one left.</summary>
        public void Read(Reader reader)
        {
            _events.Clear();
            _motion = null;
            _pose = null;
            for (byte tag = reader.ReadUInt8Unpacked(); tag != End; tag = reader.ReadUInt8Unpacked())
            {
                switch (tag)
                {
                    case EventTag:
                        _events.Add((reader.ReadUInt8Unpacked(), reader.ReadUInt32(), reader.ReadUInt8Unpacked()));
                        break;
                    case MotionTag:
                        _motion = reader.ReadBodyMotionSample();
                        break;
                    case PoseTag:
                        _pose = reader.ReadRagdollPoseSnapshot();
                        break;
                    default:
                        throw new System.IO.InvalidDataException($"Body spawn copy: unknown tag {tag}");
                }
            }
        }

        /// <summary>Hands what was read to the body, in the order the server wrote it within each kind, once.</summary>
        public void Apply(System.Action<byte, uint, byte> applyEvent, System.Action<BodyMotionSample> applyMotion,
            System.Action<RagdollPoseSnapshot> applyPose)
        {
            foreach ((byte kind, uint code, byte detail) in _events)
            {
                applyEvent(kind, code, detail);
            }

            if (_motion is BodyMotionSample motion)
            {
                applyMotion(motion);
            }

            if (_pose is RagdollPoseSnapshot pose)
            {
                applyPose(pose);
            }

            _events.Clear();
            _motion = null;
            _pose = null;
        }
    }
}
