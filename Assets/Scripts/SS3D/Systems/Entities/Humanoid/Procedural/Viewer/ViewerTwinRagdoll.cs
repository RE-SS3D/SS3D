using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The twin's ragdoll: only the twin is simulated. Its bones' rigidbodies and colliders turn back on (viewer only) and it
    /// runs as the game's <c>Ragdoll</c> does: the same joints (<see cref="RagdollMuscles"/>: soft limits, the posture drive and
    /// the sleep), the push from the movement and the root following the hips (<c>AlignToHips</c>).
    /// While it lies, its root and pose are copied onto the procedural body, which shows them and writes none of its own; both
    /// bodies then get up from the same pose, each its own way.
    /// </summary>
    internal sealed class ViewerTwinRagdoll
    {
        /// <summary>As <c>Ragdoll.ApplyPresentation</c>: the push is the movement times this, as a velocity change on every part.</summary>
        private const float RagdollPushScale = 3f;
        /// <summary>As <c>Ragdoll.AlignToHips</c>: how far over the floor under the hips the root sits.</summary>
        private const float AlignmentYDelta = 0.0051f;
        /// <summary>
        /// Viewer only: the procedural body eases into the twin's ragdoll over this, since the two bodies' poses differ when it
        /// starts (in the game the ragdoll starts from the procedural pose itself).
        /// </summary>
        private const float RagdollCopyEaseSeconds = 0.1f;

        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerTwinRagdoll(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private Rigidbody[] _twinParts;
        private Collider[] _twinPartColliders;
        private Transform[] _twinBones;
        private Vector3[] _twinRestPositions;
        private bool _twinWasRagdolled;
        private Transform[] _copyProcedural;
        private Transform[] _copyTwin;
        private Transform _proceduralHipsBone;
        private float _ragdollCopyWeight;
        private int _floorSupportMask = -1;
        private readonly RagdollMuscles _muscles = new();
        private BodyPhysics _physics;

        /// <summary>The twin has ragdoll parts to simulate.</summary>
        internal bool HasParts => _twinParts != null && _twinParts.Length > 0;

        internal void SetUp()
        {
            List<Rigidbody> parts = new();
            List<Collider> colliders = new();
            foreach (Rigidbody body in _viewer.Twin.Body.GetComponentsInChildren<Rigidbody>(true))
            {
                parts.Add(body);
                foreach (Collider collider in body.GetComponents<Collider>())
                {
                    // The ragdoll's own shapes; the trigger hit boxes stay off.
                    if (!collider.isTrigger && collider is not CharacterController)
                    {
                        colliders.Add(collider);
                    }
                }
            }

            _twinParts = parts.ToArray();
            _twinPartColliders = colliders.ToArray();

            // As Ragdoll.Awake, while the twin still holds the prefab's pose: the game's joints.
            Transform[] partBones = new Transform[_twinParts.Length];
            for (int i = 0; i < _twinParts.Length; i++)
            {
                partBones[i] = _twinParts[i].transform;
            }

            _physics = BodyPhysics.Of(_viewer.Twin.Body);
            _muscles.Build(_physics, partBones, _viewer.Twin.Animator);
            if (_viewer.TwinFloor.Hips == null)
            {
                return;
            }

            // The joints stretch the bones a little; a restart puts them back where the prefab has them.
            List<Transform> bones = new(_viewer.TwinFloor.Hips.GetComponentsInChildren<Transform>(true));
            bones.Remove(_viewer.TwinFloor.Hips);
            _twinBones = bones.ToArray();
            _twinRestPositions = new Vector3[_twinBones.Length];
            for (int i = 0; i < _twinBones.Length; i++)
            {
                _twinRestPositions[i] = _twinBones[i].localPosition;
            }
        }

        internal void Reset()
        {
            _ragdollCopyWeight = 0f;
            SetPhysics(false);
            if (_twinWasRagdolled && _twinBones != null)
            {
                for (int i = 0; i < _twinBones.Length; i++)
                {
                    _twinBones[i].localPosition = _twinRestPositions[i];
                }
            }

            _twinWasRagdolled = false;
        }

        /// <summary>The twin's bones under physics (the game's non-kinematic parts) or back under the Animator (kinematic, no collisions).</summary>
        internal void SetPhysics(bool on)
        {
            if (_twinParts == null)
            {
                return;
            }

            foreach (Collider collider in _twinPartColliders)
            {
                collider.enabled = on;
            }

            _physics.SetSimulated(on);
            foreach (Rigidbody part in _twinParts)
            {
                part.detectCollisions = on;
                part.useGravity = true;
            }
        }

        /// <summary>The twin's parts under physics from now, pushed by the movement when <paramref name="push"/> is set.</summary>
        internal void Simulate(bool push)
        {
            SetPhysics(true);
            _muscles.Activate();
            _twinWasRagdolled = true;
            _ragdollCopyWeight = 0f;
            if (!push)
            {
                return;
            }

            Vector3 movement = _viewer.Driver.TargetMovement * RagdollPushScale;
            if (movement.sqrMagnitude <= 0.01f)
            {
                return;
            }

            foreach (Rigidbody part in _twinParts)
            {
                part.AddForce(movement, ForceMode.VelocityChange);
            }
        }

        /// <summary>
        /// As <c>Ragdoll.RagdollBehavior</c> on the physics authority: the root follows the hips. Then the driver (both bodies'
        /// root) follows the twin's root and the procedural body takes the ragdoll's pose.
        /// </summary>
        internal void Follow()
        {
            EnsureRagdollCopy();
            Rigidbody hipsBody = _viewer.TwinFloor.Hips.GetComponent<Rigidbody>();
            _muscles.Tick(Time.deltaTime, hipsBody != null ? hipsBody.linearVelocity.magnitude : 0f);
            Vector3 proceduralHips = _proceduralHipsBone != null ? _proceduralHipsBone.position : Vector3.zero;
            Quaternion proceduralHipsRotation = _proceduralHipsBone != null ? _proceduralHipsBone.rotation : Quaternion.identity;
            TwinAlignToHips();
            _viewer.TwinFloor.ClearRootOffset();
            _viewer.Driver.Position = _viewer.Twin.Body.transform.position - ViewerScene.LaneOffset(ViewerScene.TwinLaneX);
            _viewer.Driver.Yaw = _viewer.Twin.Body.transform.eulerAngles.y;
            _viewer.Procedural.transform.SetPositionAndRotation(ViewerScene.LaneOffset(ViewerScene.ProceduralLaneX) + _viewer.Driver.Position, Quaternion.Euler(0f, _viewer.Driver.Yaw, 0f));
            if (_proceduralHipsBone != null)
            {
                // Moving the root moved the procedural bones: put its hips back where they were before easing them on.
                _proceduralHipsBone.SetPositionAndRotation(proceduralHips, proceduralHipsRotation);
            }

            _ragdollCopyWeight = Mathf.MoveTowards(_ragdollCopyWeight, 1f, Time.deltaTime / RagdollCopyEaseSeconds);
            CopyToProcedural(_ragdollCopyWeight);
        }

        /// <summary>As <c>Ragdoll.AlignToHips</c>: the root under the hips (on the floor below them), turned to face along them.</summary>
        private void TwinAlignToHips()
        {
            Transform root = _viewer.Twin.Body.transform;
            bool facingDown = _viewer.TwinFloor.Hips.forward.y < 0f;
            Vector3 originalHipsPosition = _viewer.TwinFloor.Hips.position;
            Vector3 newPosition = originalHipsPosition;
            if (Physics.Raycast(originalHipsPosition + (Vector3.up * 0.05f), Vector3.down, out RaycastHit hit, 2f, FloorSupportMask, QueryTriggerInteraction.Ignore))
            {
                newPosition.y = hit.point.y + AlignmentYDelta;
            }

            root.position = newPosition;
            _viewer.TwinFloor.Hips.position = originalHipsPosition;

            Vector3 desiredDirection = _viewer.TwinFloor.Hips.up * (facingDown ? 1f : -1f);
            desiredDirection.y = 0f;
            desiredDirection.Normalize();
            Quaternion originalHipsRotation = _viewer.TwinFloor.Hips.rotation;
            Vector3 rotationDifference = Quaternion.FromToRotation(root.forward, desiredDirection).eulerAngles;
            rotationDifference.x = 0f;
            rotationDifference.z = 0f;
            root.rotation *= Quaternion.Euler(rotationDifference);
            _viewer.TwinFloor.Hips.rotation = originalHipsRotation;
        }

        private int FloorSupportMask
        {
            get
            {
                if (_floorSupportMask == -1)
                {
                    _floorSupportMask = ~LayerMask.GetMask("Characters", "BodyParts", "Items", "UI", "TransparentFX", "Ignore Raycast", "StationCeiling");
                }

                return _floorSupportMask;
            }
        }

        /// <summary>
        /// The twin's ragdoll pose onto the procedural body, <paramref name="weight"/> of the way from what it shows (1: exactly): every
        /// bone's local pose (with the joints' stretch), and the hips' place in the world moved across to the procedural lane. The
        /// roots already match.
        /// </summary>
        internal void CopyToProcedural(float weight)
        {
            EnsureRagdollCopy();
            if (_copyProcedural == null)
            {
                return;
            }

            for (int i = 0; i < _copyProcedural.Length; i++)
            {
                Transform bone = _copyProcedural[i];
                _copyTwin[i].GetLocalPositionAndRotation(out Vector3 position, out Quaternion rotation);
                if (weight < 1f)
                {
                    position = Vector3.Lerp(bone.localPosition, position, weight);
                    rotation = Quaternion.Slerp(bone.localRotation, rotation, weight);
                }

                bone.SetLocalPositionAndRotation(position, rotation);
            }

            Vector3 lane = ViewerScene.LaneOffset(ViewerScene.ProceduralLaneX) - ViewerScene.LaneOffset(ViewerScene.TwinLaneX);
            Vector3 hips = _viewer.TwinFloor.Hips.position + lane;
            Quaternion hipsRotation = _viewer.TwinFloor.Hips.rotation;
            if (weight < 1f)
            {
                hips = Vector3.Lerp(_proceduralHipsBone.position, hips, weight);
                hipsRotation = Quaternion.Slerp(_proceduralHipsBone.rotation, hipsRotation, weight);
            }

            _proceduralHipsBone.SetPositionAndRotation(hips, hipsRotation);
        }

        /// <summary>Pairs each of the procedural body's bones with the twin's of the same name (both are copies of one prefab).</summary>
        private void EnsureRagdollCopy()
        {
            if (_copyProcedural != null || _viewer.ProceduralAnimator == null || _viewer.ProceduralAnimator.Rig == null || _viewer.TwinFloor.Hips == null)
            {
                return;
            }

            ProceduralRig rig = _viewer.ProceduralAnimator.Rig;
            List<Transform> procedural = new();
            List<Transform> twin = new();
            foreach (Transform bone in rig.WholeBodyBones())
            {
                Transform match = ViewerScene.FindDeep(_viewer.Twin.Body.transform, bone.name);
                if (match != null)
                {
                    procedural.Add(bone);
                    twin.Add(match);
                }
            }

            _proceduralHipsBone = rig.Hips;
            _copyProcedural = procedural.ToArray();
            _copyTwin = twin.ToArray();
        }
    }
}
