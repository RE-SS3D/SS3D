using System.Collections.Generic;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Data;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The viewer's ragdoll (Phase 4, decisions 28, 29, 38, 39): Knock down (a timed combat knockdown, the taser's 2.5 s, pushed by
    /// the movement), Collapse (Critical: until Recover), Recover and Kill. The presentation follows the game's order: dead, then
    /// a collapse (Critical or a knockdown's timer), then Downed, then standing, so a knockdown that runs out on a Downed body goes
    /// back to lying. Only the twin's ragdoll is simulated: its bones' rigidbodies and colliders turn back on (viewer only) and a
    /// copy of <c>Ragdoll</c> runs it: the push from the movement, the root following the hips (<c>AlignToHips</c>), and on
    /// recovery the game's bone blend. While it lies, its root and pose are copied onto the procedural body, which shows them and
    /// writes none of its own; both bodies then get up from the same pose, each its own way.
    /// </summary>
    public sealed partial class ProceduralAnimationViewer
    {
        private const float KnockdownSeconds = RangedWeaponProfile.TaserKnockdownSeconds;
        /// <summary>As <c>Ragdoll.ApplyPresentation</c>: the push is the movement times this, as a velocity change on every part.</summary>
        private const float RagdollPushScale = 3f;
        /// <summary>As <c>Ragdoll.AlignToHips</c>: how far over the floor under the hips the root sits.</summary>
        private const float AlignmentYDelta = 0.0051f;
        /// <summary>
        /// Viewer only: the procedural body eases into the twin's ragdoll over this, since the two bodies' poses differ when it
        /// starts (in the game the ragdoll starts from the procedural pose itself).
        /// </summary>
        private const float RagdollCopyEaseSeconds = 0.1f;

        private bool _dead;
        private bool _critical;
        private float _knockdownLeft;
        private bool _twinDead;
        private ProceduralPresentation _twinPresentation;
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

        /// <summary>The body's presentation, as the game's health and combat would set it.</summary>
        public ProceduralPresentation CurrentPresentation => _dead ? ProceduralPresentation.Dead
            : _critical || _knockdownLeft > 0f ? ProceduralPresentation.Collapsed
            : _downed ? ProceduralPresentation.Downed
            : ProceduralPresentation.Standing;

        /// <summary>Seconds until a timed knockdown runs out (0 when none runs).</summary>
        public float KnockdownLeft => _knockdownLeft;

        /// <summary>The twin's ragdoll is simulating (its <c>Ragdoll</c> state), so the procedural body copies it.</summary>
        public bool TwinRagdolled => _twinRagdoll == TwinRagdollState.Ragdoll;

        /// <summary>The ragdoll needs the twin: only its ragdoll is simulated (decision 38).</summary>
        private bool CanRagdoll => _twin != null && _showTwin && _twinParts != null && _twinParts.Length > 0
            && !CapturingActions && !CapturingInjuries && !CapturingDowned;

        private static bool IsRagdolled(ProceduralPresentation presentation) =>
            presentation == ProceduralPresentation.Collapsed || presentation == ProceduralPresentation.Dead;

        /// <summary>A timed combat knockdown (the taser's), as <c>ServerKnockdownAtLeast</c>: the longer of the time left and this one.</summary>
        public void KnockDown()
        {
            if (_dead || _critical || !CanRagdoll)
            {
                return;
            }

            _knockdownLeft = Mathf.Max(_knockdownLeft, KnockdownSeconds);
        }

        /// <summary>Critical (health's Collapsed): down until Recover. Drops a knockdown's timer, as health's untimed collapse does.</summary>
        public void Collapse()
        {
            if (_dead || !CanRagdoll)
            {
                return;
            }

            _critical = true;
            _knockdownLeft = 0f;
        }

        /// <summary>Ends a collapse or a knockdown: the body gets up, or lies down if it is still Downed.</summary>
        public void Recover()
        {
            _critical = false;
            _knockdownLeft = 0f;
        }

        /// <summary>Dead: a ragdoll for good (until Restart).</summary>
        public void Kill()
        {
            if (CanRagdoll)
            {
                _dead = true;
            }
        }

        /// <summary>As the server's <c>Ragdoll.Update</c>: a timed knockdown runs down and recovers the frame it runs out.</summary>
        private void TickKnockdown(float dt)
        {
            if (_knockdownLeft <= 0f || _dead || _critical)
            {
                return;
            }

            _knockdownLeft -= dt;
            if (_knockdownLeft <= 0f)
            {
                _knockdownLeft = 0f;
            }
        }

        private void SetUpTwinRagdoll()
        {
            List<Rigidbody> parts = new();
            List<Collider> colliders = new();
            foreach (Rigidbody body in _twin.GetComponentsInChildren<Rigidbody>(true))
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
            if (_twinHips == null)
            {
                return;
            }

            // The joints stretch the bones a little; a restart puts them back where the prefab has them.
            List<Transform> bones = new(_twinHips.GetComponentsInChildren<Transform>(true));
            bones.Remove(_twinHips);
            _twinBones = bones.ToArray();
            _twinRestPositions = new Vector3[_twinBones.Length];
            for (int i = 0; i < _twinBones.Length; i++)
            {
                _twinRestPositions[i] = _twinBones[i].localPosition;
            }
        }

        private void ResetRagdoll()
        {
            _dead = false;
            _critical = false;
            _knockdownLeft = 0f;
            _twinDead = false;
            _twinPresentation = ProceduralPresentation.Standing;
            _ragdollCopyWeight = 0f;
            SetTwinPhysics(false);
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
        private void SetTwinPhysics(bool on)
        {
            if (_twinParts == null)
            {
                return;
            }

            foreach (Collider collider in _twinPartColliders)
            {
                collider.enabled = on;
            }

            foreach (Rigidbody part in _twinParts)
            {
                part.isKinematic = !on;
                part.detectCollisions = on;
                part.useGravity = true;
            }
        }

        /// <summary>As <c>Ragdoll.ApplyCollapseVisuals</c> and the push in <c>ApplyPresentation</c>.</summary>
        private void TwinApplyCollapse(bool push)
        {
            _twinRagdoll = TwinRagdollState.Ragdoll;
            _twinInDownedPose = false;
            _twinFalling = false;
            _twinControllerOn = false;
            _twinDriversOn = false;
            // Speed 0 keeps the Animator from picking a walk when it comes back.
            _twinAnimator.SetFloat(Animations.Humanoid.MovementSpeed, 0f);
            _twinAnimator.enabled = false;
            SetTwinPhysics(true);
            _twinWasRagdolled = true;
            _ragdollCopyWeight = 0f;
            if (!push)
            {
                return;
            }

            Vector3 movement = _driver.TargetMovement * RagdollPushScale;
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
        private void TwinRagdollBehavior()
        {
            EnsureRagdollCopy();
            Vector3 proceduralHips = _proceduralHipsBone != null ? _proceduralHipsBone.position : Vector3.zero;
            Quaternion proceduralHipsRotation = _proceduralHipsBone != null ? _proceduralHipsBone.rotation : Quaternion.identity;
            TwinAlignToHips();
            _twinRootOffset = Vector3.zero;
            _twinYawOffset = 0f;
            _driver.Position = _twin.transform.position - LaneOffset(TwinLaneX);
            _driver.Yaw = _twin.transform.eulerAngles.y;
            _procedural.transform.SetPositionAndRotation(LaneOffset(ProceduralLaneX) + _driver.Position, Quaternion.Euler(0f, _driver.Yaw, 0f));
            if (_proceduralHipsBone != null)
            {
                // Moving the root moved the procedural bones: put its hips back where they were before easing them on.
                _proceduralHipsBone.SetPositionAndRotation(proceduralHips, proceduralHipsRotation);
            }

            _ragdollCopyWeight = Mathf.MoveTowards(_ragdollCopyWeight, 1f, Time.deltaTime / RagdollCopyEaseSeconds);
            CopyRagdollToProcedural(_ragdollCopyWeight);
        }

        /// <summary>As <c>Ragdoll.AlignToHips</c>: the root under the hips (on the floor below them), turned to face along them.</summary>
        private void TwinAlignToHips()
        {
            Transform root = _twin.transform;
            bool facingDown = _twinHips.forward.y < 0f;
            Vector3 originalHipsPosition = _twinHips.position;
            Vector3 newPosition = originalHipsPosition;
            if (Physics.Raycast(originalHipsPosition + (Vector3.up * 0.05f), Vector3.down, out RaycastHit hit, 2f, FloorSupportMask, QueryTriggerInteraction.Ignore))
            {
                newPosition.y = hit.point.y + AlignmentYDelta;
            }

            root.position = newPosition;
            _twinHips.position = originalHipsPosition;

            Vector3 desiredDirection = _twinHips.up * (facingDown ? 1f : -1f);
            desiredDirection.y = 0f;
            desiredDirection.Normalize();
            Quaternion originalHipsRotation = _twinHips.rotation;
            Vector3 rotationDifference = Quaternion.FromToRotation(root.forward, desiredDirection).eulerAngles;
            rotationDifference.x = 0f;
            rotationDifference.z = 0f;
            root.rotation *= Quaternion.Euler(rotationDifference);
            _twinHips.rotation = originalHipsRotation;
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
        private void CopyRagdollToProcedural(float weight)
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

            Vector3 lane = LaneOffset(ProceduralLaneX) - LaneOffset(TwinLaneX);
            Vector3 hips = _twinHips.position + lane;
            Quaternion hipsRotation = _twinHips.rotation;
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
            if (_copyProcedural != null || _proceduralAnimator == null || _proceduralAnimator.Rig == null || _twinHips == null)
            {
                return;
            }

            ProceduralRig rig = _proceduralAnimator.Rig;
            List<Transform> procedural = new();
            List<Transform> twin = new();
            foreach (Transform bone in rig.WholeBodyBones())
            {
                Transform match = FindDeep(_twin.transform, bone.name);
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

        private string TwinRagdollStatus()
        {
            return _twinRagdoll == TwinRagdollState.Ragdoll ? (_twinDead ? "dead" : "ragdoll") : TwinFloorStatus();
        }

        private void DrawRagdoll()
        {
            GUILayout.Label("Ragdoll (the twin's, copied onto the procedural body)", SmallLabel());
            GUILayout.BeginHorizontal();
            GUI.enabled = CanRagdoll && !_dead && !_critical;
            if (GUILayout.Button("Knock down (B)"))
            {
                KnockDown();
            }

            if (GUILayout.Button("Collapse"))
            {
                Collapse();
            }

            GUI.enabled = !_dead && (_critical || _knockdownLeft > 0f);
            if (GUILayout.Button("Recover"))
            {
                Recover();
            }

            GUI.enabled = CanRagdoll && !_dead;
            if (GUILayout.Button("Kill"))
            {
                Kill();
            }

            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (_proceduralAnimator != null)
            {
                string timer = _knockdownLeft > 0f ? $", up in {_knockdownLeft:F1} s" : "";
                string twin = _showTwin ? "" : " (show the twin to use the ragdoll)";
                GUILayout.Label($"{CurrentPresentation}{timer}; procedural {_proceduralAnimator.FloorPhase}, twin {TwinRagdollStatus()}{twin}", SmallLabel());
            }
        }
    }
}
