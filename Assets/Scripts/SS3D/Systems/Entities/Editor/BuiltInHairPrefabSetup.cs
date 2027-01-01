#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>
    /// Turns off every shape key saved on the hair, beard and eyebrows built into the human prefabs, which a body wears until
    /// its character's own are on. The hair was saved with <c>Hat</c> and <c>Mask</c> on, squashed for headgear that wasn't
    /// there. Idempotent; registered in <see cref="HumanPrefabRecipes"/>.
    /// </summary>
    public static class BuiltInHairPrefabSetup
    {
        private const string HumanFolder = "Assets/Content/WorldObjects/Entities/Humanoids/Human/";
        private const string HairGroupName = "03 Hair";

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
                foreach (SkinnedMeshRenderer renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (renderer.transform.parent != null && renderer.transform.parent.name == HairGroupName)
                    {
                        changed |= TurnShapesOff(renderer);
                    }
                }

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }

                return changed;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static bool TurnShapesOff(SkinnedMeshRenderer renderer)
        {
            bool changed = false;
            int count = renderer.sharedMesh != null ? renderer.sharedMesh.blendShapeCount : 0;
            for (int i = 0; i < count; i++)
            {
                if (renderer.GetBlendShapeWeight(i) != 0f)
                {
                    renderer.SetBlendShapeWeight(i, 0f);
                    changed = true;
                }
            }

            return changed;
        }
    }
}
#endif
