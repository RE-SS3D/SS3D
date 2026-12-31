using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>Where the hand goes to take an item out of storage, or to put it away.</summary>
    public enum StorageSpot : byte
    {
        /// <summary>A pocket, on the front of the reaching arm's hip.</summary>
        Pocket = 0,
        /// <summary>The belt, at the front of the waist.</summary>
        Belt = 1,
        /// <summary>The bag on the back, over the shoulder.</summary>
        Back = 2,
        /// <summary>Storage on a worn piece, on the chest.</summary>
        Chest = 3,
        /// <summary>Suit storage, behind the hip.</summary>
        SuitStorage = 4,
        /// <summary>Something held in the other hand.</summary>
        OtherHand = 5,
        /// <summary>A container in the world (a locker, a crate): the reach goes to its point.</summary>
        World = 6,
        /// <summary>The ID or PDA on the right hip (Human.prefab's <c>IDHold</c>), by the right hand.</summary>
        Hip = 7,
        /// <summary>The same by the left hand, across the front of the body.</summary>
        HipAcross = 8,
        /// <summary>Beside the reaching arm's thigh, no storage: where the hand stops to press an injector into it.</summary>
        Thigh = 9,
    }

    /// <summary>
    /// Where each worn container sits on the body and how the reach goes there: the bone it rides, its offset in the body's
    /// frame (out to the reaching side, up, forward, metres at full height), how far the elbow points out, up and back, the
    /// waist bend and shoulder twist, and when the hand gets there. The offsets follow the bone through walking, the height
    /// morph and either animated body.
    /// </summary>
    public static class BodyStorageSpots
    {
        public readonly struct Spot
        {
            public Spot(HumanBodyBones anchor, Vector3 offset, Vector3 elbow, float bend, float twist, float contactSeconds)
            {
                Anchor = anchor;
                Offset = offset;
                Elbow = elbow;
                Bend = bend;
                Twist = twist;
                ContactSeconds = contactSeconds;
            }

            /// <summary>The bone the spot rides (for <see cref="StorageSpot.OtherHand"/>, the other hand).</summary>
            public HumanBodyBones Anchor { get; }
            /// <summary>Out toward the reaching arm's side, up, forward, metres at full height.</summary>
            public Vector3 Offset { get; }
            /// <summary>The way the elbow points: out toward the reaching side, up, forward.</summary>
            public Vector3 Elbow { get; }
            /// <summary>Forward bend at the waist, degrees.</summary>
            public float Bend { get; }
            /// <summary>Shoulder turn bringing the reaching side forward (negative: back), degrees.</summary>
            public float Twist { get; }
            /// <summary>Seconds from the start of the reach until the hand is there and the item moves.</summary>
            public float ContactSeconds { get; }
        }

        private static readonly Spot[] Table =
        {
            // Pocket
            new(HumanBodyBones.Hips, new Vector3(0.16f, -0.08f, 0.09f), new Vector3(0.6f, -0.2f, -0.5f), 4f, 2f, 0.2f),
            // Belt
            new(HumanBodyBones.Hips, new Vector3(0.07f, 0.02f, 0.14f), new Vector3(0.7f, -0.3f, -0.2f), 3f, 3f, 0.2f),
            // Back, over the shoulder (the human avatar maps no chest bone, so the upper body rides the spine)
            new(HumanBodyBones.Spine, new Vector3(0.12f, 0.29f, -0.24f), new Vector3(0.4f, 0.6f, 0.4f), -4f, -14f, 0.28f),
            // Chest
            new(HumanBodyBones.Spine, new Vector3(0.04f, 0.12f, 0.15f), new Vector3(0.7f, -0.6f, 0f), 0f, 2f, 0.2f),
            // Suit storage
            new(HumanBodyBones.Spine, new Vector3(0.18f, -0.06f, -0.08f), new Vector3(0.7f, -0.1f, -0.4f), 2f, -8f, 0.24f),
            // Other hand: across the front to it, the elbow forward so the arm goes round the body, not through it
            new(HumanBodyBones.RightHand, new Vector3(0.17f, 0.1f, 0.17f), new Vector3(0.3f, -0.5f, 0.8f), 6f, 20f, 0.2f),
            // World: the reach to a point bends by its height; only the time is used.
            new(HumanBodyBones.Hips, Vector3.zero, Vector3.down, 0f, 0f, 0.25f),
            // Right hip: the hand beside it, the elbow back
            new(HumanBodyBones.Hips, new Vector3(0.23f, 0.04f, -0.04f), new Vector3(0.6f, 0.1f, -0.8f), 3f, -6f, 0.2f),
            // Across to the right hip, which is away from the left arm's side: elbow forward, round the body
            new(HumanBodyBones.Hips, new Vector3(-0.16f, 0.05f, 0.12f), new Vector3(0.3f, -0.3f, 0.9f), 14f, 35f, 0.2f),
            // Thigh: an injector's length out from it, the elbow up and back for a jab down into it
            new(HumanBodyBones.Hips, new Vector3(0.27f, -0.05f, 0.17f), new Vector3(0.8f, 0.2f, -0.5f), 10f, 4f, 0.25f),
        };

        public static Spot Of(StorageSpot spot) => Table[(int)spot];

        /// <summary>
        /// The spot of a worn container of <paramref name="type"/> on the body itself, for a reach by the right or left hand.
        /// </summary>
        public static StorageSpot For(ContainerType type, bool rightHand)
        {
            return type switch
            {
                ContainerType.Pocket => StorageSpot.Pocket,
                ContainerType.Belt => StorageSpot.Belt,
                ContainerType.Bag => StorageSpot.Back,
                ContainerType.Identification or ContainerType.Pda => rightHand ? StorageSpot.Hip : StorageSpot.HipAcross,
                ContainerType.SuitStorage => StorageSpot.SuitStorage,
                ContainerType.Hand => StorageSpot.OtherHand,
                _ => StorageSpot.Chest,
            };
        }

        /// <summary>Containers whose items go into storage with a reach; clothing slots equip at once.</summary>
        public static bool IsStorageSlot(ContainerType type) => type is ContainerType.Pocket or ContainerType.Belt or ContainerType.Bag
            or ContainerType.Identification or ContainerType.Pda or ContainerType.SuitStorage;

        /// <summary>
        /// The spot's world point for a reach by the right or left hand: from the anchor bone, in the body's frame
        /// (<paramref name="body"/> is the root rotation), scaled by the body's height.
        /// </summary>
        public static Vector3 Point(StorageSpot spot, Vector3 anchor, Quaternion body, bool rightHand, float scale)
        {
            Vector3 offset = Of(spot).Offset;
            offset.x *= rightHand ? 1f : -1f;
            return anchor + (body * (offset * scale));
        }
    }
}
