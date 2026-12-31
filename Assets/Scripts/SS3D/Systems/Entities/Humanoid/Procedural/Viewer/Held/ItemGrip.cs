using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Where a hand holds an item: the item's grip point (its <c>AttachmentPoint</c>) in the item root's frame, the way
    /// <c>ContainerItemDisplay.GripInItem</c> measures it, so <see cref="Position"/> is in the root's local units. The
    /// hand's hold socket lands on the grip point, so the item sits in the hand turned by the inverse of
    /// <see cref="Rotation"/> (<see cref="ViewerHeldItem.PlaceByGrip"/>).
    /// </summary>
    public readonly struct ItemGrip
    {
        /// <summary>Positions closer than this (squared, item units) and turns closer than <see cref="SameDegrees"/> are the same grip.</summary>
        private const float SameDistanceSquared = 1e-8f;
        private const float SameDegrees = 0.01f;

        public ItemGrip(Vector3 position, Quaternion rotation)
        {
            Position = position;
            Rotation = rotation;
        }

        /// <summary>The grip point in the item root's local space.</summary>
        public Vector3 Position { get; }

        /// <summary>The grip's axes in the item root's frame (the hand's: knuckles out -X on the right hand, thumb +Z).</summary>
        public Quaternion Rotation { get; }

        /// <summary>
        /// The grip's mirror image, what the left hand takes when the item has no grip of its own for it
        /// (<see cref="ContainerItemDisplay.MirrorGrip"/>).
        /// </summary>
        public ItemGrip Mirrored(bool acrossZ = false)
        {
            Vector3 position = Position;
            Quaternion rotation = Rotation;
            ContainerItemDisplay.MirrorGrip(acrossZ, ref position, ref rotation);
            return new ItemGrip(position, rotation);
        }

        /// <summary>Whether two grips are the same to within a tenth of a micrometre and a hundredth of a degree.</summary>
        public bool Same(ItemGrip other) =>
            (Position - other.Position).sqrMagnitude < SameDistanceSquared && Quaternion.Angle(Rotation, other.Rotation) < SameDegrees;

        /// <summary>The item root's pose in the socket's frame when held by this grip (<paramref name="itemScale"/> is the root's local scale).</summary>
        public void ItemInSocket(Vector3 itemScale, out Vector3 position, out Quaternion rotation)
        {
            rotation = Quaternion.Inverse(Rotation);
            position = rotation * -Vector3.Scale(Position, itemScale);
        }

        /// <summary>
        /// The grip that holds the item at <paramref name="position"/> and <paramref name="rotation"/> in the hold socket's frame
        /// (the inverse of <see cref="ItemInSocket"/>; <paramref name="itemScale"/> is the root's local scale).
        /// </summary>
        public static ItemGrip FromItemInSocket(Vector3 itemScale, Vector3 position, Quaternion rotation)
        {
            Quaternion grip = Quaternion.Inverse(rotation);
            Vector3 point = -(grip * position);
            return new ItemGrip(new Vector3(Divide(point.x, itemScale.x), Divide(point.y, itemScale.y), Divide(point.z, itemScale.z)), grip);
        }

        /// <summary>
        /// The grip after the item is moved in the hand: turned by <paramref name="turn"/> about the socket (the grip point,
        /// which stays in the hand) and then moved by <paramref name="move"/>, both in the socket's own axes.
        /// </summary>
        public ItemGrip Shifted(Vector3 itemScale, Vector3 move, Quaternion turn)
        {
            ItemInSocket(itemScale, out Vector3 itemPosition, out Quaternion itemRotation);
            itemPosition = (turn * itemPosition) + move;
            itemRotation = turn * itemRotation;
            return FromItemInSocket(itemScale, itemPosition, itemRotation);
        }

        private static float Divide(float value, float scale) => Mathf.Abs(scale) < 1e-6f ? value : value / scale;
    }
}
