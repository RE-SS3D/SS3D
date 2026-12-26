using FishNet.Serializing;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// One tick of a ragdoll's pose, as its physics authority had it (Documents/architecture/systems/body-network.md
    /// Phase 1). The root and the bones come from the same instant, so a peer that shows them together can't show the
    /// bones from a different tick than the root.
    /// <para>
    /// A struct holding an array: a copy shares <see cref="BoneRotations"/> with the original. Keep a snapshot with
    /// <see cref="CopyFrom"/> into one of your own (<see cref="WithBones"/>), never by assignment.
    /// </para>
    /// </summary>
    public struct RagdollPoseSnapshot
    {
        /// <summary>The network tick the pose belongs to.</summary>
        public uint Tick;

        /// <summary>
        /// Which collapse this is, counted by the sender. A new value starts a new timeline on every receiver; the last value
        /// a receiver closed is ignored, so a late packet from the last fall can't start the next one.
        /// </summary>
        public byte Collapse;

        /// <summary>The moving grid the root is relative to (<see cref="BodyGridFrame"/>); 0 is the world.</summary>
        public ushort Grid;

        public Vector3 RootPosition;
        public Quaternion RootRotation;

        /// <summary>The hips' position in their parent (the armature), so the height morph's scale needs no extra care.</summary>
        public Vector3 HipsLocalPosition;

        /// <summary>Each bone's rotation in its parent, in <see cref="RagdollPoseRig"/> order (the hips first).</summary>
        public Quaternion[] BoneRotations;

        public int BoneCount => BoneRotations?.Length ?? 0;

        /// <summary>A snapshot with room for <paramref name="boneCount"/> bones, to fill and reuse.</summary>
        public static RagdollPoseSnapshot WithBones(int boneCount) =>
            new() { RootRotation = Quaternion.identity, BoneRotations = new Quaternion[boneCount] };

        /// <summary>Copies <paramref name="source"/> into this snapshot's own arrays. False when the bone counts differ.</summary>
        public bool CopyFrom(in RagdollPoseSnapshot source)
        {
            if (source.BoneCount != BoneCount)
            {
                return false;
            }

            Tick = source.Tick;
            Collapse = source.Collapse;
            Grid = source.Grid;
            RootPosition = source.RootPosition;
            RootRotation = source.RootRotation;
            HipsLocalPosition = source.HipsLocalPosition;
            System.Array.Copy(source.BoneRotations, BoneRotations, BoneCount);
            return true;
        }

        /// <summary>
        /// Writes the pose <paramref name="t"/> of the way from <paramref name="from"/> to <paramref name="to"/> into
        /// <paramref name="into"/>, whose tick stays as it was; a root that changed grids holds until the later pose. All three must have the same bone count.
        /// </summary>
        public static void Lerp(in RagdollPoseSnapshot from, in RagdollPoseSnapshot to, float t, ref RagdollPoseSnapshot into)
        {
            into.Collapse = to.Collapse;
            float root = from.Grid == to.Grid ? t : t >= 1f ? 1f : 0f;
            into.Grid = root >= 1f ? to.Grid : from.Grid;
            into.RootPosition = Vector3.Lerp(from.RootPosition, to.RootPosition, root);
            into.RootRotation = Quaternion.Slerp(from.RootRotation, to.RootRotation, root);
            into.HipsLocalPosition = Vector3.Lerp(from.HipsLocalPosition, to.HipsLocalPosition, t);
            for (int i = 0; i < into.BoneRotations.Length; i++)
            {
                into.BoneRotations[i] = Quaternion.Slerp(from.BoneRotations[i], to.BoneRotations[i], t);
            }
        }

        /// <summary>
        /// Whether <paramref name="other"/> differs from this pose by more than a millimetre anywhere or a bone by more than
        /// <paramref name="degrees"/>: a ragdoll at rest stops sending.
        /// </summary>
        public bool Differs(in RagdollPoseSnapshot other, float metres = 0.001f, float degrees = 0.2f)
        {
            if (other.BoneCount != BoneCount || other.Grid != Grid)
            {
                return true;
            }

            float sqr = metres * metres;
            if ((RootPosition - other.RootPosition).sqrMagnitude > sqr
                || (HipsLocalPosition - other.HipsLocalPosition).sqrMagnitude > sqr
                || Quaternion.Angle(RootRotation, other.RootRotation) > degrees)
            {
                return true;
            }

            for (int i = 0; i < BoneRotations.Length; i++)
            {
                if (Quaternion.Angle(BoneRotations[i], other.BoneRotations[i]) > degrees)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// FishNet serializer for <see cref="RagdollPoseSnapshot"/>: positions as floats, rotations packed to 4 bytes each
    /// (FishNet's smallest-three, 10 bits an axis). About 90 bytes for a Human.
    /// </summary>
    public static class RagdollPoseSnapshotSerializer
    {
        /// <summary>More bones than any body has; a larger count on the wire is a malformed packet.</summary>
        public const int MaxBones = 64;

        /// <summary>
        /// The bone array a read snapshot fills, one per bone count, so a received pose allocates nothing. Every receiver copies
        /// it (<see cref="RagdollPoseBuffer.Add"/>) or sends it on before the next read, on the main thread.
        /// </summary>
        private static readonly Quaternion[][] ReadBones = new Quaternion[MaxBones + 1][];

        public static void WriteRagdollPoseSnapshot(this Writer writer, RagdollPoseSnapshot snapshot)
        {
            writer.WriteUInt32(snapshot.Tick);
            writer.WriteUInt8Unpacked(snapshot.Collapse);
            writer.WriteUInt16(snapshot.Grid);
            writer.WriteVector3(snapshot.RootPosition);
            writer.WriteQuaternion32(snapshot.RootRotation);
            writer.WriteVector3(snapshot.HipsLocalPosition);
            int count = Mathf.Min(snapshot.BoneCount, MaxBones);
            writer.WriteUInt8Unpacked((byte)count);
            for (int i = 0; i < count; i++)
            {
                writer.WriteQuaternion32(snapshot.BoneRotations[i]);
            }
        }

        public static RagdollPoseSnapshot ReadRagdollPoseSnapshot(this Reader reader)
        {
            RagdollPoseSnapshot snapshot = new()
            {
                Tick = reader.ReadUInt32(),
                Collapse = reader.ReadUInt8Unpacked(),
                Grid = reader.ReadUInt16(),
                RootPosition = reader.ReadVector3(),
                RootRotation = reader.ReadQuaternion32(),
                HipsLocalPosition = reader.ReadVector3(),
            };

            int count = Mathf.Min(reader.ReadUInt8Unpacked(), MaxBones);
            snapshot.BoneRotations = ReadBones[count] ??= new Quaternion[count];
            for (int i = 0; i < count; i++)
            {
                snapshot.BoneRotations[i] = reader.ReadQuaternion32();
            }

            return snapshot;
        }
    }
}
