using FishNet.Object;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// A blast is one velocity change, not a wind: the atmos field would overwrite it within a tick
    /// and caps it at <see cref="SS3D.Systems.Atmospherics.AtmosWind.MaxSpeed"/>. The server moves every body it hits: a
    /// standing owned body in its movement step, any other with its own bones or controller.
    /// </summary>
    public partial class Ragdoll
    {
        /// <summary>The top of combat.md §5's knockdown range.</summary>
        private const float BlastKnockdownSeconds = 3f;

        /// <summary>Upward speed per unit of planar speed: a body sliding on its limbs stops within a metre.</summary>
        private const float LaunchLift = 0.25f;

        private Vector3 _blastShove;

        /// <summary>Server: how long a shove's topple still falls under extra gravity (<see cref="KnockdownPush.ToppleSnapSeconds"/>).</summary>
        private float _toppleSnapLeft;

        /// <summary>A shoved body falls under extra gravity for a moment after it topples, so it lands fast (physics step).</summary>
        private void TickToppleSnap()
        {
            if (_toppleSnapLeft <= 0f)
            {
                return;
            }

            _toppleSnapLeft -= Time.fixedDeltaTime;
            if (_currentState != RagdollState.Ragdoll || !IsRagdollPhysicsAuthority() || !HasFloorSupport())
            {
                return;
            }

            Vector3 extra = Physics.gravity * KnockdownPush.ToppleExtraGravity;
            foreach (Transform part in _ragdollParts)
            {
                if (part.TryGetComponent(out Rigidbody body) && !body.isKinematic)
                {
                    body.AddForce(extra, ForceMode.Acceleration);
                }
            }
        }

        /// <summary>
        /// Server: a hit that leaves the body standing knocks it back, away from <paramref name="hitFrom"/>, by
        /// <paramref name="shoveShare"/> of a shove's push (a shove is 1 m at <see cref="BodyPushStep.ShoveDecayRate"/>). A body
        /// already down, or a hit with no origin, is left be.
        /// </summary>
        [Server]
        public void ServerKnockBack(Vector3? hitFrom, float shoveShare)
        {
            if (!hitFrom.HasValue || shoveShare <= 0f || _presentation != BodyPresentationState.Locomotion)
            {
                return;
            }

            Vector3 away = transform.position - hitFrom.Value;
            away.y = 0f;
            if (away.sqrMagnitude < 1e-4f)
            {
                return;
            }

            ServerApplyBlast(away.normalized * (BodyPushStep.ShoveDecayRate * shoveShare), false);
        }

        /// <param name="velocity">Planar velocity, from <see cref="SS3D.Systems.StructuralDamage.BlastPush"/>.</param>
        /// <param name="knockdown">Whether this blast floors the body; anything else only shoves an upright one.</param>
        [Server]
        public void ServerApplyBlast(Vector3 velocity, bool knockdown)
        {
            if (knockdown)
            {
                ServerBlastKnockdown();
            }
            // Boots hold against moving air, but a blast that floors the wearer ends that (armor.md §3).
            else if (TryGetComponent(out EvaGearController gear) && gear.ServerAnchored())
            {
                return;
            }

            if (_deathRagdoll || !Owner.IsValid || _presentation != BodyPresentationState.Locomotion)
            {
                FeelBlast(velocity);
            }
            else if (TryGetComponent(out HumanoidLivingController living))
            {
                // Standing or floating, the server's step takes the shove (P4.4); the owner sees it with the reconcile.
                living.ServerShove(velocity);
            }
        }

        private void ServerBlastKnockdown()
        {
            if (!IsKnockedDown)
            {
                // Same recovery rule as wind: a body thrown over a hole does not stand up on nothing.
                _windKnockdown = true;
                ServerKnockdown(BlastKnockdownSeconds);
            }
            // Do not convert an existing health-owned timeless collapse to a timed knockdown.
            else if (_isKnockdownTimed)
            {
                _knockdownTimer = Mathf.Max(_knockdownTimer, BlastKnockdownSeconds);
            }
        }

        private void FeelBlast(Vector3 velocity)
        {
            // Human.prefab ships this component disabled until something needs its updates.
            enabled = true;
            if (_currentState == RagdollState.Ragdoll)
                LaunchBones(velocity);
            else
                _blastShove = velocity;
        }

        private void LaunchBones(Vector3 velocity)
        {
            if (!IsRagdollPhysicsAuthority()) return;
            ServerWakeRagdoll();
            // Bones in space have no gravity, so any lift there would carry them off the station's plane for good.
            if (HasFloorSupport()) velocity.y = velocity.magnitude * LaunchLift;

            foreach (Transform part in _ragdollParts)
            {
                Rigidbody body = part.GetComponent<Rigidbody>();
                if (!body.isKinematic) body.AddForce(velocity, ForceMode.VelocityChange);
            }
        }

        private void TickBlastShove(float seconds)
        {
            if (_blastShove == Vector3.zero) return;
            if (!MovesUprightHere())
            {
                _blastShove = Vector3.zero;
                return;
            }

            MoveUpright(_blastShove * seconds);
            _blastShove *= Mathf.Exp(-BodyPushStep.ShoveDecayRate * seconds);
            if (_blastShove.sqrMagnitude < 0.01f) _blastShove = Vector3.zero;
        }
    }
}
