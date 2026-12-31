using System.Collections.Generic;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities.Grabbing;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Server: a burning body that threw itself down and rolls the fire out (<see cref="FireRollRules"/>). It turns the
    /// ragdoll's bones about the line from the hips to the head, which every client then sees in the body's pose. Put on a body
    /// the first time it rolls.
    /// </summary>
    public sealed class FireRoll : MonoBehaviour
    {
        /// <summary>Half as thick as a lying body, metres: how far it travels as it turns.</summary>
        private const float BodyRadius = 0.17f;

        /// <summary>How fast the bones take up the turn, a second: they give where the floor or a wall is in the way.</summary>
        private const float Grip = 14f;

        /// <summary>The hips are this near the floor once the body has dropped, metres.</summary>
        private const float LyingHeight = 0.45f;

        private readonly List<Rigidbody> _bones = new();
        private HumanHealthController _health;
        private Ragdoll _ragdoll;
        private Transform _hips;
        private Transform _head;
        private float _start;

        /// <summary>The fire goes out faster meanwhile.</summary>
        public bool IsRolling { get; private set; }

        /// <summary>Whether <paramref name="health"/>'s body burns and could roll it out now. Any peer: the owner's key and menu ask too.</summary>
        public static bool MayRoll(HumanHealthController health) =>
            health != null && FireRollRules.MayRoll(
                NapalmSubSystem.IsAlight(health.NetworkObject),
                FireRollRules.IsAwake(health.Snapshot),
                BodyGrab.IsHeld(health),
                StowRegistry.IsStowed(health.gameObject),
                health.TryGetComponent(out HumanoidBodyStateMachine body) && body.Snapshot.IsFloating);

        /// <summary>Server: the body drops and rolls, if it may and doesn't already.</summary>
        public static bool ServerBegin(HumanHealthController health)
        {
            if (health == null || !health.IsServerInitialized || !MayRoll(health) || !health.TryGetComponent(out Ragdoll ragdoll))
            {
                return false;
            }

            FireRoll roll = health.TryGetComponent(out FireRoll before) ? before : health.gameObject.AddComponent<FireRoll>();
            return roll.Begin(health, ragdoll);
        }

        /// <summary>
        /// Server: keeps the body down while it rolls, whatever shortened the knockdown. Someone who shook it calls this at once:
        /// with the time run out, it could get up before the next physics step.
        /// </summary>
        public void ServerHoldDown()
        {
            if (PeerGuard.RefuseOnClient(this)) return;
            if (IsRolling)
            {
                _ragdoll.ServerKnockdownAtLeast(FireRollRules.StayDownSeconds);
            }
        }

        /// <summary>Server: the fire burned out under the roll, rather than being put out by someone else.</summary>
        public void ServerBurnedOut()
        {
            if (PeerGuard.RefuseOnClient(this)) return;
            enabled = false;
            if (FireRollRules.IsAwake(_health.Snapshot))
            {
                Tell(ActionMessageKeys.FireRolledOut);
            }
        }

        private bool Begin(HumanHealthController health, Ragdoll ragdoll)
        {
            if (IsRolling || !Cache(health, ragdoll))
            {
                return false;
            }

            IsRolling = true;
            enabled = true;
            _start = Time.time;
            _ragdoll.ServerKnockdownAtLeast(FireRollRules.StayDownSeconds, transform.TransformPoint(new Vector3(0f, 1.2f, -0.5f)));
            Tell(ActionMessageKeys.FireRoll);
            return true;
        }

        private bool Cache(HumanHealthController health, Ragdoll ragdoll)
        {
            if (_hips != null)
            {
                return true;
            }

            _health = health;
            _ragdoll = ragdoll;
            if (!TryGetComponent(out Animator animator) || !animator.isHuman)
            {
                return false;
            }

            _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            _head = animator.GetBoneTransform(HumanBodyBones.Head);
            foreach (RagdollPart part in GetComponentsInChildren<RagdollPart>(true))
            {
                if (part.TryGetComponent(out Rigidbody bone))
                {
                    _bones.Add(bone);
                }
            }

            return _hips != null && _head != null;
        }

        private void FixedUpdate()
        {
            int roll = FireRollRules.RollAt(Time.time - _start);
            if (roll >= FireRollRules.MostRolls || !MayRoll(_health))
            {
                enabled = false;
                return;
            }

            ServerHoldDown();
            if (_ragdoll.IsRagdollPhase && Physics.Raycast(_hips.position, Vector3.down, LyingHeight, ProceduralGameBody.GroundMask, QueryTriggerInteraction.Ignore))
            {
                _ragdoll.ServerWakeRagdoll();
                Turn(FireRollRules.Side(roll));
            }
        }

        private void OnDisable() => IsRolling = false;

        /// <summary>One physics step of a log's roll: every bone goes round the body's length together, and the body with it over the floor.</summary>
        private void Turn(float side)
        {
            Vector3 middle = _hips.position;
            Vector3 along = _head.position - middle;
            along.y = 0f;
            if (along.sqrMagnitude < 0.01f)
            {
                return;
            }

            Vector3 spin = along.normalized * (side * 2f * Mathf.PI / FireRollRules.RollSeconds);
            Vector3 travel = Vector3.Cross(spin, Vector3.up * BodyRadius);
            float share = Mathf.Clamp01(Grip * Time.fixedDeltaTime);
            foreach (Rigidbody bone in _bones)
            {
                if (bone == null || bone.isKinematic)
                {
                    continue;
                }

                Vector3 wanted = travel + Vector3.Cross(spin, bone.worldCenterOfMass - middle);
                bone.linearVelocity = Vector3.Lerp(bone.linearVelocity, wanted, share);
                bone.angularVelocity = Vector3.Lerp(bone.angularVelocity, spin, share);
            }
        }

        private void Tell(string line) =>
            InteractionNarration.Raise(new InteractionNarration(line, (byte)ActionVisibility.Public, _health.NetworkObject, null, null));
    }
}
