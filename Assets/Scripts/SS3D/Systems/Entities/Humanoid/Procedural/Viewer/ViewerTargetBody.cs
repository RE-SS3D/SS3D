using System.Collections.Generic;
using SS3D.Systems.Health;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Another person for the Actions mode to strike or shove: a copy of the procedural body's meshes and bones (its clothes
    /// included, the hidden parts left out), standing still in the Idle key pose and facing the body. Only what draws is copied; nothing on it runs. Each
    /// hit zone's point is on its surface toward the attacker, so a fist pulled onto it meets the skin, not the bone.
    /// </summary>
    internal sealed class ViewerTargetBody
    {
        private readonly GameObject _holder;
        private readonly ProceduralRig _rig;

        private ViewerTargetBody(GameObject holder, ProceduralRig rig)
        {
            _holder = holder;
            _rig = rig;
        }

        /// <summary>A still copy of <paramref name="source"/> in <paramref name="pose"/>, under <paramref name="parent"/>; null when the copy has no rig.</summary>
        internal static ViewerTargetBody Build(GameObject source, HumanoidKeyPose pose, Transform parent)
        {
            GameObject holder = new("Target person");
            holder.transform.SetParent(parent, false);
            Dictionary<Transform, Transform> copies = new();
            Transform root = CopyTransforms(source.transform, holder.transform, copies);
            root.localPosition = Vector3.zero;
            root.localRotation = Quaternion.identity;
            CopyRenderers(source.transform, copies);
            if (!ProceduralRig.TryCreate(root, out ProceduralRig rig, out string error))
            {
                UnityEngine.Debug.LogWarning($"[ViewerTargetBody] The target person has no rig: {error}");
                Object.DestroyImmediate(holder);
                return null;
            }

            if (pose != null)
            {
                rig.ApplyPose(pose);
            }

            return new ViewerTargetBody(holder, rig);
        }

        internal void SetActive(bool active)
        {
            if (_holder.activeSelf != active)
            {
                _holder.SetActive(active);
            }
        }

        /// <summary>Stands the person at <paramref name="feet"/> (world space), facing <paramref name="facing"/>.</summary>
        internal void Place(Vector3 feet, Quaternion facing)
        {
            _holder.transform.SetPositionAndRotation(feet, facing);
        }

        /// <summary>The zone's point on the person's surface toward <paramref name="from"/>, world space.</summary>
        internal Vector3 ZonePoint(BodyZone zone, Vector3 from)
        {
            (Vector3 centre, float depth) = zone switch
            {
                BodyZone.Head => (_rig.Head.position + (Vector3.up * 0.08f), 0.1f),
                BodyZone.Groin => (_rig.Hips.position, 0.11f),
                BodyZone.LeftLeg => (Mid(HumanoidBoneNames.ThighLeft, HumanoidBoneNames.LowerLegLeft), 0.07f),
                BodyZone.RightLeg => (Mid(HumanoidBoneNames.ThighRight, HumanoidBoneNames.LowerLegRight), 0.07f),
                _ => (_rig.Chest.position, 0.12f),
            };
            Vector3 toward = from - centre;
            toward.y = 0f;
            return toward.sqrMagnitude > 1e-6f ? centre + (toward.normalized * depth) : centre;
        }

        private Vector3 Mid(string upper, string lower)
        {
            Transform a = ViewerScene.FindDeep(_rig.Root, upper);
            Transform b = ViewerScene.FindDeep(_rig.Root, lower);
            return a != null && b != null ? Vector3.Lerp(a.position, b.position, 0.5f) : _rig.Hips.position;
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
