using System.Collections.Generic;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Shoving;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Another person for the Actions mode to strike or shove: a copy of the procedural body's meshes and bones (its clothes
    /// included, the hidden parts left out) with a procedural body of its own, standing in idle and facing the attacker. A punch
    /// or a shove lands on it as on a player: the game's flinch from that side, and the game's knockback carries its root, which
    /// its feet step after. Each hit zone's point is on its surface toward the attacker, so a fist pulled onto it meets the skin,
    /// not the bone.
    /// </summary>
    internal sealed class ViewerTargetBody
    {
        /// <summary>How long a hit's flinch takes to die away.</summary>
        private const float FlinchSeconds = 1.5f;

        private readonly GameObject _holder;
        private readonly ProceduralHumanoidAnimator _body;
        private readonly HumanoidKeyPoseLibrary _poses;

        private Vector3 _home;
        // How far the hits have carried it from home, and the push still carrying it.
        private Vector3 _carried;
        private Vector3 _push;
        private float _hitAt = float.NegativeInfinity;
        private int _flinchSequence;
        private byte _flinchStrength;
        private Vector3 _hitDirection;

        private ViewerTargetBody(GameObject holder, ProceduralHumanoidAnimator body, HumanoidKeyPoseLibrary poses)
        {
            _holder = holder;
            _body = body;
            _poses = poses;
        }

        /// <summary>A hit is still moving it, or has left it away from where it stood.</summary>
        internal bool Reacting => Time.time - _hitAt < FlinchSeconds || _carried.sqrMagnitude > 1e-6f;

        /// <summary>
        /// A copy of <paramref name="source"/>'s looks under <paramref name="parent"/>, on <paramref name="prefab"/>'s rest pose (a
        /// procedural body reads its joints from the pose it starts in); null when the copy has no rig.
        /// </summary>
        internal static ViewerTargetBody Build(GameObject source, GameObject prefab, HumanoidKeyPoseLibrary poses,
            HumanoidActionLibrary actions, Transform parent)
        {
            GameObject holder = new("Target person");
            holder.transform.SetParent(parent, false);
            Dictionary<Transform, Transform> copies = new();
            Transform root = CopyTransforms(source.transform, holder.transform, copies);
            root.localPosition = Vector3.zero;
            root.localRotation = Quaternion.identity;
            CopyRenderers(source.transform, copies);
            Rest(source.transform, prefab.transform, copies);
            ProceduralHumanoidAnimator body = root.gameObject.AddComponent<ProceduralHumanoidAnimator>();
            if (body.Rig == null)
            {
                UnityEngine.Debug.LogWarning($"[ViewerTargetBody] The target person has no rig: {body.Problem}");
                Object.DestroyImmediate(holder);
                return null;
            }

            body.Configure(poses, actions);
            return new ViewerTargetBody(holder, body, poses);
        }

        /// <summary>A bare hands' punch from <paramref name="from"/> (world space): the game's flinch and its knockback.</summary>
        internal void Punched(Vector3 from)
        {
            HitKnockback.TryGetPush(_holder.transform.position, from, MeleeHitInteraction.HitPushShoveShare, true, out Vector3 push);
            Hit(from, HitReaction.FlinchStrength(MeleeWeaponProfile.Fists.BruteDamage), push);
        }

        /// <summary>A shove from <paramref name="from"/> (world space), as <see cref="BodyShove"/> does to someone standing clear.</summary>
        internal void Shoved(Vector3 from, Vector3 shoverForward)
        {
            Vector3 direction = ShoveRules.Direction(from, _holder.transform.position, shoverForward);
            Hit(from, BodyShove.PushFlinch, direction * (ShoveRules.Speed * ShoveRules.BodyPushShare));
        }

        /// <summary>Back where it stood, at once.</summary>
        internal void StandAgain()
        {
            _hitAt = float.NegativeInfinity;
            _push = Vector3.zero;
            if (_carried == Vector3.zero)
            {
                return;
            }

            _carried = Vector3.zero;
            _holder.transform.position = _home;
            // Placed, not walked there: the body forgets its motion and stands where it is.
            _body.Configure(_poses);
        }

        /// <summary>Every frame: the push carries it on, dying away as the game's does, and its body is told what hit it.</summary>
        internal void Tick(float dt)
        {
            _carried += _push * dt;
            _push *= Mathf.Exp(-BodyPushStep.ShoveDecayRate * dt);
            if (_push.sqrMagnitude < BodyPushStep.ShoveRestSpeed * BodyPushStep.ShoveRestSpeed)
            {
                _push = Vector3.zero;
            }

            _body.Combat = new ProceduralCombatState
            {
                FlinchSequence = _flinchSequence,
                FlinchStrength = _flinchStrength,
                HasHitDirection = _flinchSequence > 0,
                HitDirection = _hitDirection,
            };
            _body.BodyState = new ProceduralBodyState { Presentation = ProceduralPresentation.Standing, HasIntent = true };
        }

        /// <summary>The hit's direction goes through the snapshot's code, so it is as coarse here as on a peer.</summary>
        private void Hit(Vector3 from, byte strength, Vector3 push)
        {
            Transform root = _holder.transform;
            byte code = HitDirectionCode.Encode(root.position, root.rotation, from);
            _hitDirection = HitDirectionCode.TryGetPush(code, root.rotation, out Vector3 direction) ? direction : -root.forward;
            _flinchSequence++;
            _flinchStrength = strength;
            _push = push;
            _hitAt = Time.time;
        }

        internal void SetActive(bool active)
        {
            if (_holder.activeSelf != active)
            {
                _holder.SetActive(active);
            }
        }

        /// <summary>Stands the person at <paramref name="feet"/> (world space), facing <paramref name="facing"/>, plus what hits carried it.</summary>
        internal void Place(Vector3 feet, Quaternion facing)
        {
            _home = feet;
            _holder.transform.SetPositionAndRotation(feet + _carried, facing);
        }

        /// <summary>The zone's point on the person's surface toward <paramref name="from"/>, world space.</summary>
        internal Vector3 ZonePoint(BodyZone zone, Vector3 from)
        {
            (Vector3 centre, float depth) = zone switch
            {
                BodyZone.Head => (_body.Rig.Head.position + (Vector3.up * 0.08f), 0.1f),
                BodyZone.Groin => (_body.Rig.Hips.position, 0.11f),
                BodyZone.LeftLeg => (Mid(HumanoidBoneNames.ThighLeft, HumanoidBoneNames.LowerLegLeft), 0.07f),
                BodyZone.RightLeg => (Mid(HumanoidBoneNames.ThighRight, HumanoidBoneNames.LowerLegRight), 0.07f),
                _ => (_body.Rig.Chest.position, 0.12f),
            };
            Vector3 toward = from - centre;
            toward.y = 0f;
            return toward.sqrMagnitude > 1e-6f ? centre + (toward.normalized * depth) : centre;
        }

        /// <summary>Every bone the prefab has, back to its own rest (the source was copied mid-pose).</summary>
        private static void Rest(Transform source, Transform prefab, Dictionary<Transform, Transform> copies)
        {
            foreach (KeyValuePair<Transform, Transform> pair in copies)
            {
                if (pair.Key == source)
                {
                    continue;
                }

                string path = pair.Key.name;
                for (Transform up = pair.Key.parent; up != null && up != source; up = up.parent)
                {
                    path = $"{up.name}/{path}";
                }

                Transform rest = prefab.Find(path);
                if (rest != null)
                {
                    pair.Value.SetLocalPositionAndRotation(rest.localPosition, rest.localRotation);
                }
            }
        }

        private Vector3 Mid(string upper, string lower)
        {
            Transform a = ViewerScene.FindDeep(_body.Rig.Root, upper);
            Transform b = ViewerScene.FindDeep(_body.Rig.Root, lower);
            return a != null && b != null ? Vector3.Lerp(a.position, b.position, 0.5f) : _body.Rig.Hips.position;
        }

        private static Transform CopyTransforms(Transform source, Transform parent, Dictionary<Transform, Transform> copies)
        {
            GameObject copy = new(source.name);
            copy.SetActive(source.gameObject.activeSelf);
            Transform copyTransform = copy.transform;
            copyTransform.SetParent(parent, false);
            copyTransform.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
            copyTransform.localScale = source.localScale;
            copies[source] = copyTransform;
            for (int i = 0; i < source.childCount; i++)
            {
                CopyTransforms(source.GetChild(i), copyTransform, copies);
            }

            return copyTransform;
        }

        /// <summary>The skinned and plain meshes, each on its copied transform, the skins bound to the copied bones.</summary>
        private static void CopyRenderers(Transform source, Dictionary<Transform, Transform> copies)
        {
            foreach (SkinnedMeshRenderer skin in source.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!skin.enabled || !copies.TryGetValue(skin.transform, out Transform at))
                {
                    continue;
                }

                SkinnedMeshRenderer copy = at.gameObject.AddComponent<SkinnedMeshRenderer>();
                copy.sharedMesh = skin.sharedMesh;
                copy.sharedMaterials = skin.sharedMaterials;
                Transform[] bones = skin.bones;
                Transform[] mapped = new Transform[bones.Length];
                for (int b = 0; b < bones.Length; b++)
                {
                    mapped[b] = bones[b] != null && copies.TryGetValue(bones[b], out Transform bone) ? bone : null;
                }

                copy.bones = mapped;
                copy.rootBone = skin.rootBone != null && copies.TryGetValue(skin.rootBone, out Transform rootBone) ? rootBone : null;
                copy.localBounds = skin.localBounds;
                copy.updateWhenOffscreen = true;
                int shapes = skin.sharedMesh != null ? skin.sharedMesh.blendShapeCount : 0;
                for (int s = 0; s < shapes; s++)
                {
                    copy.SetBlendShapeWeight(s, skin.GetBlendShapeWeight(s));
                }
            }

            foreach (MeshRenderer renderer in source.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!renderer.enabled || !renderer.TryGetComponent(out MeshFilter filter) || !copies.TryGetValue(renderer.transform, out Transform at))
                {
                    continue;
                }

                at.gameObject.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                MeshRenderer copy = at.gameObject.AddComponent<MeshRenderer>();
                copy.sharedMaterials = renderer.sharedMaterials;
            }
        }
    }
}
