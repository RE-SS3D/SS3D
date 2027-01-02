#if UNITY_EDITOR
using System.Linq;
using SS3D.Systems.Furniture;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Tier-B recipe (registered on <see cref="InventoryContentPrefabRecipes"/>): wires what lockers do. Each root
    /// gets <see cref="Draggable"/> (Documents/archive/plans/drag-and-zero-g.plan.md, M15), <see cref="LockerDoor"/> on its
    /// door leaf and <see cref="LockerSpill"/>; its storage gets <see cref="LockerContents"/>. The Animators go: the door
    /// swings itself. <see cref="LockerPresetSetup"/> then packs each type. Idempotent.
    /// </summary>
    public static class LockerPrefabSetup
    {
        private const string DoorName = "Door";

        public static string[] LockerPaths => new[] { "Locker", "LockerSecure", "SecurityLocker" }
            .Concat(LockerVariantSetup.Names)
            .Select(name => LockerVariantSetup.Prefabs + name + ".prefab")
            .ToArray();

        /// <summary>How many lockers it changed.</summary>
        public static int SetupAll()
        {
            int changed = LockerVariantSetup.SetupAll();
            foreach (string path in LockerPaths)
            {
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (!Setup(root))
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

            return changed + LockerPresetSetup.SetupAll();
        }

        private static bool Setup(GameObject root)
        {
            bool changed = false;
            foreach (Animator animator in root.GetComponentsInChildren<Animator>(true))
            {
                Object.DestroyImmediate(animator);
                changed = true;
            }

            changed |= Ensure<Draggable>(root);
            changed |= Ensure<LockerDoor>(root);
            changed |= Ensure<LockerSpill>(root);

            SerializedObject door = new(root.GetComponent<LockerDoor>());
            SerializedProperty leaf = door.FindProperty("_leaf");
            Transform wanted = root.transform.Find(DoorName);
            if (leaf.objectReferenceValue != wanted)
            {
                leaf.objectReferenceValue = wanted;
                door.ApplyModifiedPropertiesWithoutUndo();
                changed = true;
            }

            foreach (AttachedContainer storage in root.GetComponentsInChildren<AttachedContainer>(true))
            {
                changed |= Ensure<LockerContents>(storage.gameObject);
            }

            return changed;
        }

        private static bool Ensure<T>(GameObject on)
            where T : Component
        {
            if (on.TryGetComponent(out T _))
            {
                return false;
            }

            on.AddComponent<T>();
            return true;
        }
    }
}
#endif
