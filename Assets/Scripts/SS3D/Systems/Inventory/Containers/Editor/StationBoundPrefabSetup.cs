#if UNITY_EDITOR
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>
    /// Marks the items that never leave the station with <see cref="StationBound"/> (/tg/ <c>stationloving</c>: the nuke
    /// disk). Idempotent; runs from <see cref="InventoryContentPrefabRecipes"/>.
    /// </summary>
    public static class StationBoundPrefabSetup
    {
        public static readonly string[] Paths =
        {
            ItemSizeWeightTable.ItemsRoot + "Functional/Tools/Command/NuclearAuthenticationDisk.prefab",
        };

        /// <summary>Returns how many prefabs it changed.</summary>
        public static int SetupAll()
        {
            int changed = 0;
            foreach (string path in Paths)
            {
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (root.TryGetComponent(out StationBound _) || !root.TryGetComponent(out Item _))
                        continue;

                    root.AddComponent<StationBound>();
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
    }
}
#endif
