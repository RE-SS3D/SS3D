using System;
using System.Collections.Generic;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// The one writer of a body's kinematic bones and its colliders' <see cref="Collider.enabled"/>, on every peer
    /// (contributor-scale debt K1). Each system states its own reason and takes only that one back, so a limb cut off inside a
    /// disposal unit stays off when the body climbs out, and a body woken in there does not fall through the floor. A bone is
    /// under physics while no reason holds it; a collider is on while no reason holds it, and one that was off already when
    /// its first reason came is never switched on here.
    /// <para>
    /// A severed limb's bone keeps simulating without its collider: its joint hangs it from the torso, so holding it still
    /// would pin the ragdoll in the air. A walking body's <see cref="CharacterController"/> belongs to its movement
    /// controller, which reads the stow itself.
    /// </para>
    /// Added on first use (<see cref="Of"/>), not in the prefab.
    /// </summary>
    [AddComponentMenu("")]
    [DisallowMultipleComponent]
    public sealed class BodyPhysics : MonoBehaviour
    {
        [Flags]
        private enum Reason : byte
        {
            None = 0,

            /// <summary>The Animator or the received pose moves the bones, not physics. A body starts here.</summary>
            NotSimulated = 1 << 0,

            /// <summary>The ragdoll has lain still (<see cref="RagdollMuscles.IsResting"/>).</summary>
            Resting = 1 << 1,

            /// <summary>Shut in a disposal unit, riding its pipes or lying in a bed (<see cref="StowRegistry"/>).</summary>
            Stowed = 1 << 2,

            /// <summary>The limb is cut off; never taken back.</summary>
            Severed = 1 << 3,

            /// <summary>The body has burst; never taken back.</summary>
            Gibbed = 1 << 4,

            /// <summary>A skeleton keeps its person's pose until they have turned to ash (<c>HumanSkeleton</c>).</summary>
            Standing = 1 << 5,
        }

        private readonly Dictionary<Collider, Reason> _collidersOff = new();
        private readonly List<Collider> _found = new();
        private IReadOnlyList<Rigidbody> _bones = Array.Empty<Rigidbody>();
        private Reason _bonesHeld = Reason.NotSimulated;

        /// <summary>The ragdoll lies resting, whatever else holds its bones.</summary>
        public bool IsResting => (_bonesHeld & Reason.Resting) != 0;

        /// <summary>The owner of <paramref name="body"/>'s physics; <paramref name="body"/> is the body's root.</summary>
        public static BodyPhysics Of(GameObject body) =>
            body.TryGetComponent(out BodyPhysics physics) ? physics : body.AddComponent<BodyPhysics>();

        /// <summary>The ragdoll's bones, held from now on by whatever reasons already stand.</summary>
        public void SetBones(IReadOnlyList<Rigidbody> bones)
        {
            _bones = bones;
            ApplyBones();
        }

        /// <summary>Whether the ragdoll runs on this peer: false while the Animator or the received pose moves the bones.</summary>
        public void SetSimulated(bool simulated) => HoldBones(Reason.NotSimulated, !simulated);

        public void SetResting(bool resting) => HoldBones(Reason.Resting, resting);

        /// <summary>The ragdoll keeps the pose it is in, in the air if need be, until this is taken back and it drops.</summary>
        public void SetStanding(bool standing) => HoldBones(Reason.Standing, standing);

        /// <summary>
        /// Held by a disposal unit, its pipes or a bed (<see cref="StowRegistry"/>). <paramref name="inTheOpen"/>: the bones
        /// hold still, and the body can still be touched.
        /// </summary>
        public void SetStowed(bool stowed, bool inTheOpen = false)
        {
            if (stowed && !inTheOpen)
            {
                bool walks = TryGetComponent(out HumanoidLivingController _);
                GetComponentsInChildren(true, _found);
                foreach (Collider part in _found)
                {
                    if (!(walks && part is CharacterController))
                    {
                        SwitchOff(part, Reason.Stowed);
                    }
                }
            }
            else if (!stowed)
            {
                // Before the bones: they must not simulate without their colliders.
                ReleaseColliders(Reason.Stowed);
            }

            HoldBones(Reason.Stowed, stowed);
        }

        /// <summary>A cut-off limb's collider goes off for good.</summary>
        public void Sever(Collider part) => SwitchOff(part, Reason.Severed);

        /// <summary>A burst body stops colliding and moving for good. What it carries is left as it is.</summary>
        public void Gib()
        {
            GetComponentsInChildren(false, _found);
            foreach (Collider part in _found)
            {
                if (part.GetComponentInParent<Item>() == null)
                {
                    SwitchOff(part, Reason.Gibbed);
                }
            }

            HoldBones(Reason.Gibbed, true);
        }

        private void HoldBones(Reason reason, bool held)
        {
            Reason next = held ? _bonesHeld | reason : _bonesHeld & ~reason;
            if (next == _bonesHeld)
            {
                return;
            }

            _bonesHeld = next;
            ApplyBones();
        }

        private void ApplyBones()
        {
            bool kinematic = _bonesHeld != Reason.None;
            foreach (Rigidbody bone in _bones)
            {
                if (bone == null || bone.isKinematic == kinematic)
                {
                    continue;
                }

                bone.isKinematic = kinematic;
                if (!kinematic)
                {
                    bone.WakeUp();
                }
            }
        }

        private void SwitchOff(Collider part, Reason reason)
        {
            if (_collidersOff.TryGetValue(part, out Reason held))
            {
                _collidersOff[part] = held | reason;
                // An item's own physics may have switched it back on since.
                part.enabled = false;
                return;
            }

            if (part.enabled)
            {
                _collidersOff.Add(part, reason);
                part.enabled = false;
            }
        }

        private void ReleaseColliders(Reason reason)
        {
            _found.Clear();
            _found.AddRange(_collidersOff.Keys);
            foreach (Collider part in _found)
            {
                Reason left = _collidersOff[part] & ~reason;
                if (left != Reason.None && part != null)
                {
                    _collidersOff[part] = left;
                    continue;
                }

                _collidersOff.Remove(part);
                if (part != null)
                {
                    part.enabled = true;
                }
            }
        }
    }
}
