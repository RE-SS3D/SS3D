#if UNITY_EDITOR
using System;
using SS3D.Systems.Health;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="HumanPrefabRecipes"/>): the living body draws its own parts. Takes
    /// <see cref="BodyPartLook"/>, which only a loose part item needs, off the parts nested in the human prefabs, and turns
    /// on the parts' skinned meshes there: the part prefabs keep the living body's mesh switched off, so a loose part draws
    /// one copy. <c>BodyPartBakeRecipe.BakeAll</c> runs it too, as a bake puts both back. Idempotent.
    /// </summary>
    public static class HumanBodyPartsPrefabSetup
    {
        private const string HumanFolder = "Assets/Content/WorldObjects/Entities/Humanoids/Human/";
        private const string PartsFolder = HumanFolder + "HumanBodyParts/";

        private static readonly string[] Humans = { HumanFolder + "Human.prefab", HumanFolder + "TestHuman.prefab" };

        /// <summary>True when it changed either prefab.</summary>
        public static bool Wire()
        {
            bool changed = false;
            foreach (string path in Humans)
            {
                changed |= Wire(path);
            }

            return changed;
        }

        private static bool Wire(string path)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                bool changed = false;
                foreach (BodyPartLook look in root.GetComponentsInChildren<BodyPartLook>(true))
                {
                    UnityEngine.Object.DestroyImmediate(look);
                    changed = true;
                }

                foreach (SkinnedMeshRenderer skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (skin.enabled || !IsFromPartPrefab(skin))
                    {
                        continue;
                    }

                    skin.enabled = true;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(skin);
                    changed = true;
                }

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    UnityEngine.Debug.Log($"[HumanBodyPartsPrefabSetup] {path} draws its own body parts");
                }

                return changed;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static bool IsFromPartPrefab(Component component)
        {
            UnityEngine.Object source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(component);
            return source != null && AssetDatabase.GetAssetPath(source).StartsWith(PartsFolder, StringComparison.Ordinal);
        }
    }
}
#endif
