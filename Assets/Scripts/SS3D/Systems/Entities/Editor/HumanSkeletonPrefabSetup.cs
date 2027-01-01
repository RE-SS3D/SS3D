#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
using FishNet.Observing;
using SS3D.Editor.PrefabKit;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Examine;
using SS3D.Systems.Health;
using SS3D.Systems.Selection;
using SS3D.Systems.Vision;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="HumanPrefabRecipes"/>, last): builds <c>HumanSkeleton.prefab</c>, what a dusted
    /// person leaves (<see cref="HumanSkeleton"/>), out of <c>Human.prefab</c> as it is now: its bones with their colliders,
    /// rigidbodies and joints, and what ragdolls, streams and drags a body, with the skeleton's mesh on them. Rerun it after a
    /// change to the human's ragdoll, so the two fall alike. It only reads <c>Human.prefab</c>. Idempotent.
    /// </summary>
    public static class HumanSkeletonPrefabSetup
    {
        public const string SkeletonPrefabPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanSkeleton.prefab";

        private const string ModelPath = "Assets/Art/Models/Entities/Humanoids/Skeleton/Skeleton.fbx";
        private const string ExaminePath = "Assets/Content/Data/Examine/String/Entities/Humanoids/HumanSkeleton.asset";
        private const string ArmatureName = "HumanArmature";

        // A worn slot of the human, for how a body's meshes are drawn: its layer, probes and shadows.
        private const string DrawnLike = "Jumpsuit";

        private static readonly Type[] KeptOnRoot =
        {
            typeof(NetworkObject), typeof(NetworkObserver), typeof(Animator), typeof(AnimationOrchestrator),
            typeof(HumanoidBodyStateMachine), typeof(HumanoidRigReferences), typeof(Ragdoll), typeof(BodyTimeline),
            typeof(BodyDraggable), typeof(Selectable), typeof(SimpleExaminable),
        };

        /// <summary>Whether the prefab is there now.</summary>
        public static bool Wire()
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
            ExamineData examine = AssetDatabase.LoadAssetAtPath<ExamineData>(ExaminePath);
            if (model == null || examine == null)
            {
                UnityEngine.Debug.LogError($"[HumanSkeletonPrefabSetup] Missing {ModelPath} or {ExaminePath}");
                return false;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(BodyDraggablePrefabSetup.HumanPrefabPath);
            try
            {
                root.name = "HumanSkeleton";
                root.tag = "Untagged";
                Transform armature = root.transform.Find(ArmatureName);
                SkinnedMeshRenderer bones = model.GetComponentInChildren<SkinnedMeshRenderer>(true);
                SkinnedMeshRenderer drawn = AddMesh(root);
                foreach (Transform child in Children(root.transform))
                {
                    if (child != armature && child != drawn.transform)
                    {
                        Object.DestroyImmediate(child.gameObject);
                    }
                }

                StripBones(armature, new HashSet<string>(bones.bones.Select(bone => bone.name)));
                Strip(root, component => KeptOnRoot.Contains(component.GetType()));
                Draw(drawn, bones, armature);

                root.AddComponent<RagdollThudAudio>();
                root.AddComponent<VisionCulledBody>();
                SetField(root.AddComponent<HumanSkeleton>(), "_armature", armature);
                SetField(root.GetComponent<SimpleExaminable>(), "key", examine);
                root.GetComponent<HumanoidRigReferences>().AutoBindBones();

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, SkeletonPrefabPath);
                NetworkObject networkObject = saved.GetComponent<NetworkObject>();
                NetworkPrefabBehaviours.Rebuild(networkObject);
                PrefabUtility.SavePrefabAsset(saved);
                return NetworkPrefabRegistration.Register(networkObject);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static SkinnedMeshRenderer AddMesh(GameObject root)
        {
            SkinnedMeshRenderer like = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(slot => slot.name == DrawnLike);
            GameObject mesh = new("Skeleton") { layer = like.gameObject.layer };
            mesh.transform.SetParent(root.transform, false);
            SkinnedMeshRenderer drawn = mesh.AddComponent<SkinnedMeshRenderer>();
            EditorUtility.CopySerialized(like, drawn);
            return drawn;
        }

        // The model's bones have the human's names.
        private static void Draw(SkinnedMeshRenderer drawn, SkinnedMeshRenderer model, Transform armature)
        {
            Dictionary<string, Transform> bones = armature.GetComponentsInChildren<Transform>(true).ToDictionary(bone => bone.name);
            drawn.sharedMesh = model.sharedMesh;
            drawn.sharedMaterials = model.sharedMaterials;
            drawn.bones = model.bones.Select(bone => bones[bone.name]).ToArray();
            drawn.rootBone = bones[model.rootBone.name];
            drawn.localBounds = model.localBounds;
        }

        // Of what hangs in the armature, only the bones, and on them only what ragdolls.
        private static void StripBones(Transform bone, HashSet<string> names)
        {
            foreach (Transform child in Children(bone))
            {
                if (names.Contains(child.name))
                {
                    StripBones(child, names);
                }
                else
                {
                    Object.DestroyImmediate(child.gameObject);
                }
            }

            bool ragdolls = bone.TryGetComponent(out RagdollPart _);
            Strip(bone.gameObject, component => ragdolls && component is RagdollPart or Collider or Rigidbody or Joint);
        }

        // One at a time, each once nothing left on the object needs it.
        private static void Strip(GameObject from, Func<Component, bool> keeps)
        {
            while (true)
            {
                Component[] all = from.GetComponents<Component>();
                Component next = Array.Find(all, component => component is not Transform && !keeps(component)
                    && !all.Any(other => other != component && Needs(other.GetType(), component)));
                if (next == null)
                {
                    break;
                }

                Object.DestroyImmediate(next);
            }

            foreach (Component left in from.GetComponents<Component>())
            {
                if (left is not Transform && !keeps(left))
                {
                    UnityEngine.Debug.LogError($"[HumanSkeletonPrefabSetup] {left.GetType().Name} is still on {from.name}: something kept needs it");
                }
            }
        }

        private static bool Needs(Type type, Component component) =>
            type.GetCustomAttributes(typeof(RequireComponent), true).Cast<RequireComponent>()
                .SelectMany(need => new Type[] { need.m_Type0, need.m_Type1, need.m_Type2 })
                .Any(needed => needed != null && needed.IsInstanceOfType(component));

        private static Transform[] Children(Transform of) => of.Cast<Transform>().ToArray();

        private static void SetField(Object target, string field, Object value)
        {
            SerializedObject fields = new(target);
            fields.FindProperty(field).objectReferenceValue = value;
            fields.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
#endif
