using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Npc;
using UnityEditor;
using UnityEngine;

namespace EditorTests.Npc
{
    /// <summary>
    /// Every NPC's animator plays clips from its own model. Generic clips bind by transform path from the armature root,
    /// and each model names its root after itself (<c>RatGrey Rig</c>, <c>RatBrown Rig</c>), so another model's clips
    /// play nothing: the brown rat stood frozen and skipped its death.
    /// </summary>
    public class NpcAnimationBindingTests
    {
        [Test]
        public void EachNpcAnimator_PlaysClipsFromItsOwnModel()
        {
            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Content/WorldObjects/Entities" });
            int checkedCount = 0;
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null || prefab.GetComponent<NpcActor>() == null)
                {
                    continue;
                }

                foreach (Animator animator in prefab.GetComponentsInChildren<Animator>(true))
                {
                    if (animator.runtimeAnimatorController == null)
                    {
                        continue;
                    }

                    string model = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(animator.gameObject);
                    string[] foreign = animator.runtimeAnimatorController.animationClips
                        .Select(AssetDatabase.GetAssetPath)
                        .Where(clipPath => clipPath != model)
                        .Distinct()
                        .ToArray();
                    Assert.IsEmpty(foreign, $"{path}: its model is {model}, but its controller plays clips from another model");
                    checkedCount++;
                }
            }

            Assert.Greater(checkedCount, 0, "no NPC prefab with an animator was found");
        }
    }
}
