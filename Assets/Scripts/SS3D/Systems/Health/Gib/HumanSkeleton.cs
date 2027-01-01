using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// What is left of a dusted person (<see cref="HumanDusting"/>): their skeleton, a body with no meat on it. It is a
    /// dead person's ragdoll and nothing else of theirs: no health, no inventory and nobody in it, so it is dragged, shoved,
    /// stuffed into a locker and blown about like a corpse, and can't be revived, searched, cut up or played.
    /// <para>
    /// It starts where and as its person stood, their height, without the limbs they had lost, holds that pose while they turn to
    /// ash around it (<see cref="DustAway"/>), then drops, onto a pile of that ash. The pose goes to every client as any ragdoll's does
    /// (<see cref="BodyTimeline"/>).
    /// </para>
    /// </summary>
    [RequireComponent(typeof(Ragdoll))]
    public sealed class HumanSkeleton : NetworkActor
    {
        private static readonly BodyZone[] Limbs =
        {
            BodyZone.Head, BodyZone.LeftArm, BodyZone.RightArm, BodyZone.LeftLeg, BodyZone.RightLeg,
        };

        [Tooltip("The bones' parent, with the human's bones under it by the human's names.")]
        [SerializeField] private Transform _armature;

        /// <summary>The person's height, as the scale of their bones.</summary>
        private readonly SyncVar<float> _height = new(1f);

        private readonly SyncVar<BodyZoneMask> _missing = new(BodyZoneMask.None);

        // Server: when it stops standing, or 0.
        private float _dropsAt;

        /// <summary>The first bone, which carries the rest.</summary>
        public Transform Hips => _armature.GetChild(0);

        /// <summary>Server: whether it still stands as its person did.</summary>
        public bool IsStanding => _dropsAt > 0f;

        /// <summary>
        /// Server: a skeleton in <paramref name="person"/>'s place and pose, on every client, which drops after
        /// <paramref name="seconds"/>.
        /// </summary>
        public static HumanSkeleton ServerStandIn(HumanHealthController person, HumanSkeleton prefab, float seconds)
        {
            Transform at = person.transform;
            IReadOnlyDictionary<string, Transform> bones = HumanGibbing.Skeleton(person.gameObject);
            HumanSkeleton skeleton = Instantiate(prefab, at.position, at.rotation);
            if (bones.TryGetValue(skeleton._armature.name, out Transform armature))
            {
                skeleton._height.Value = armature.localScale.y;
            }

            BodyZoneMask missing = BodyZoneMask.None;
            foreach (BodyZone zone in Limbs)
            {
                missing |= person.Snapshot.IsZoneSevered(zone) ? (BodyZoneMask)(1 << (int)zone) : BodyZoneMask.None;
            }

            skeleton._missing.Value = missing;
            skeleton.ShowBuild();
            skeleton.PoseLike(bones);
            person.ServerManager.Spawn(skeleton.NetworkObject);
            BodyPhysics.Of(skeleton.GameObject).SetStanding(true);
            skeleton.GetComponent<Ragdoll>().ServerDeathRagdoll();
            skeleton._dropsAt = Time.time + Mathf.Max(seconds, Time.fixedDeltaTime);
            return skeleton;
        }

        /// <summary>
        /// Turns each bone as the person's bone of its name is turned. A client does it too, for the bones no pose is sent of
        /// (fingers, hands and feet).
        /// </summary>
        internal void PoseLike(IReadOnlyDictionary<string, Transform> person)
        {
            foreach (Transform bone in _armature.GetComponentsInChildren<Transform>(true))
            {
                if (bone == _armature || !person.TryGetValue(bone.name, out Transform theirs) || theirs == null)
                {
                    continue;
                }

                if (bone == Hips)
                {
                    // Where they are drawn, which for someone walking is not quite where their root is.
                    bone.SetPositionAndRotation(theirs.position, theirs.rotation);
                    continue;
                }

                bone.localRotation = theirs.localRotation;
            }

            // An interpolated body moved only through its Transform can snap back.
            foreach (Rigidbody part in _armature.GetComponentsInChildren<Rigidbody>(true))
            {
                part.position = part.transform.position;
                part.rotation = part.transform.rotation;
            }
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            // On every peer before it is first drawn: a client hears that it is Dead, which stops the Animator too, only later.
            BodyAnimator.Of(GetComponent<Animator>()).SuppressPosing(BodyAnimator.Suppression.Skeleton, true);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (!IsServerInitialized)
            {
                ShowBuild();
            }
        }

        private void Update()
        {
            if (_dropsAt <= 0f || Time.time < _dropsAt)
            {
                return;
            }

            _dropsAt = 0f;
            BodyPhysics.Of(GameObject).SetStanding(false);
            // It lay still all that time, which may have put it to rest.
            GetComponent<Ragdoll>().ServerWakeRagdoll();
            // Under the hips: the root needn't be under someone who lay down.
            HumanDusting.LeaveAsh(new Vector3(Hips.position.x, transform.position.y, Hips.position.z));
        }

        // Its height, and the limbs it lacks.
        private void ShowBuild()
        {
            _armature.localScale = Vector3.one * _height.Value;
            foreach (BodyZone zone in Limbs)
            {
                if (!_missing.Value.Contains(zone))
                {
                    continue;
                }

                Transform bone = HumanAnatomyController.CollapseZoneBone(_armature, zone);
                if (bone == null)
                {
                    continue;
                }

                foreach (Collider part in bone.GetComponentsInChildren<Collider>(true))
                {
                    BodyPhysics.Of(GameObject).Sever(part);
                }
            }
        }
    }
}
