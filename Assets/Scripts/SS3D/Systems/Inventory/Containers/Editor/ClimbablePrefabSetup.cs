#if UNITY_EDITOR
using SS3D.Systems.Furniture;
using SS3D.Systems.StructuralDamage;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="InventoryContentPrefabRecipes"/>): the furniture a body climbs onto (catalog U45).
    /// Adds a <see cref="Climbable"/> on the root with /tg/'s times, and to the glass table what breaks it under a body. The top is
    /// the root's own box collider. Idempotent.
    /// </summary>
    public static class ClimbablePrefabSetup
    {
        private const string Tables = "Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/";

        /// <summary>Climb: seconds to get up; Recovery: seconds until the climber moves again; Shatters: it breaks under them.</summary>
        private static readonly (string Path, float Climb, float Recovery, bool Shatters)[] Furniture =
        {
            (Tables + "TableSteel.prefab", 2f, 2f, false),
            (Tables + "TableWood.prefab", 2f, 2f, false),
            (Tables + "TablePoker.prefab", 2f, 2f, false),
            (Tables + "TableGlass.prefab", 2f, 2f, true),
        };

        /// <summary>BatchMode: <c>-executeMethod SS3D.Systems.Inventory.Containers.Editor.ClimbablePrefabSetup.RunBatch</c>.</summary>
        public static void RunBatch()
        {
            Debug.Log($"[ClimbablePrefabSetup] Climbable furniture: updated {SetupAll()} prefab(s).");
            AssetDatabase.SaveAssets();
        }

        /// <summary>How many prefabs it changed.</summary>
        public static int SetupAll()
        {
            int changed = 0;
            foreach ((string path, float climb, float recovery, bool shatters) in Furniture)
            {
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (!Apply(root, climb, recovery, shatters))
                    {
                        continue;
                    }

                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    changed++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            return changed;
        }

        /// <summary>Makes <paramref name="root"/> climbable; false when it already was, with these times.</summary>
        public static bool Apply(GameObject root, float climb, float recovery, bool shatters)
        {
            if (!root.TryGetComponent(out BoxCollider top))
            {
                Debug.LogError($"[ClimbablePrefabSetup] {root.name} has no box collider on its root to stand on.");
                return false;
            }

            bool changed = false;
            if (!root.TryGetComponent(out Climbable climbable))
            {
                climbable = root.AddComponent<Climbable>();
                changed = true;
            }

            if (shatters && !root.TryGetComponent(out ShattersUnderfoot _))
            {
                root.AddComponent<ShattersUnderfoot>();
                changed = true;
            }

            SerializedObject serialized = new(climbable);
            serialized.FindProperty("_climbSeconds").floatValue = climb;
            serialized.FindProperty("_recoverySeconds").floatValue = recovery;
            serialized.FindProperty("_top").objectReferenceValue = top;
            changed |= serialized.ApplyModifiedPropertiesWithoutUndo();
            return changed;
        }
    }
}
#endif
