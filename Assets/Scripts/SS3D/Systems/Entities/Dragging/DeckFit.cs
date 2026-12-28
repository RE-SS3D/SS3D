using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Dragging
{
    /// <summary>
    /// Turns a long piece of furniture on the deck without putting any of it into a wall, a window or a door: what a turn would
    /// push into one moves the piece off it instead, and a turn there is no room for waits. <see cref="DeckSweep"/> is the
    /// same for a move.
    /// </summary>
    public sealed class DeckFit
    {
        /// <summary>Touching: less than this into something is not in it, m.</summary>
        private const float Skin = 0.005f;

        /// <summary>The furthest one step of a turn moves the piece off a wall, m.</summary>
        private const float MaxPush = 0.2f;

        private const int Passes = 3;

        private readonly List<Collider> _own = new();
        private readonly Collider[] _near = new Collider[32];
        private Vector3 _centre;
        private Vector3 _extents;
        private int _mask;

        /// <summary>
        /// Takes <paramref name="target"/>'s solid colliders and the box around them, relative to it and clear of the floor.
        /// </summary>
        public void Capture(Transform target, Vector3 centre, Vector3 extents)
        {
            _mask = LayerMask.GetMask("Default", "Walls");
            _centre = centre;
            _extents = extents;
            _own.Clear();
            foreach (Collider solid in target.GetComponentsInChildren<Collider>())
            {
                // Physics works out an overlap only from a simple or a convex shape.
                if (solid.enabled && !solid.isTrigger && (solid is not MeshCollider mesh || mesh.convex))
                {
                    _own.Add(solid);
                }
            }
        }

        /// <summary>Whether any of <paramref name="target"/> is in something where it stands.</summary>
        public bool Overlaps(Transform target) => Deepest(target, target.position, target.rotation, out _) > Skin;

        /// <summary>Turns <paramref name="target"/> to <paramref name="facing"/>, off what is in the way; false when there is no room to.</summary>
        public bool Turn(Transform target, Quaternion facing)
        {
            Vector3 at = target.position;
            float deep = Deepest(target, at, facing, out Vector3 way);
            for (int pass = 0; pass < Passes && deep > Skin; pass++)
            {
                at += way * deep;
                deep = Deepest(target, at, facing, out way);
            }

            // One that already stood in something may turn as long as that goes no deeper.
            bool fits = deep <= Skin || deep <= Deepest(target, target.position, target.rotation, out _);
            if (!fits || (at - target.position).sqrMagnitude > MaxPush * MaxPush)
            {
                return false;
            }

            target.SetPositionAndRotation(at, facing);
            return true;
        }

        // From the transform, not the colliders' bounds: those only catch up with this frame's move at the next physics step.
        private float Deepest(Transform target, Vector3 position, Quaternion rotation, out Vector3 way)
        {
            way = Vector3.zero;
            float deepest = 0f;
            Quaternion turn = rotation * Quaternion.Inverse(target.rotation);
            int count = Physics.OverlapBoxNonAlloc(position + (rotation * _centre), _extents, _near, rotation, _mask, QueryTriggerInteraction.Ignore);
            float deck = count > 0 ? DeckSweep.DeckUnder(target) : 0f;
            for (int i = 0; i < count; i++)
            {
                Transform thing = _near[i].transform;
                if (thing.IsChildOf(target) || DeckSweep.PassesOver(_near[i], deck))
                {
                    continue;
                }

                foreach (Collider own in _own)
                {
                    if (own == null || !Physics.ComputePenetration(own, position + (turn * (own.transform.position - target.position)),
                        turn * own.transform.rotation, _near[i], thing.position, thing.rotation, out Vector3 apart, out float depth))
                    {
                        continue;
                    }

                    // Up or down is the floor it stands on, or a low thing it stands over.
                    apart.y = 0f;
                    if (depth > deepest && apart.sqrMagnitude > DragRules.OverlapAcrossShareSquared)
                    {
                        deepest = depth;
                        way = apart.normalized;
                    }
                }
            }

            return deepest;
        }
    }
}
