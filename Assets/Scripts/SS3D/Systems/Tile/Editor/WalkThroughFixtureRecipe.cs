#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Tile.Editor
{
    /// <summary>
    /// Tier-B recipe: people walk through floor fixtures and chairs. Every solid collider on a pipe device (valves,
    /// pumps, filters, mixers, manifolds, injectors, meters), a floor atmos machine (vents, scrubbers, intakes, the gas
    /// pump) or a chair sits on the <see cref="LayerName"/> physics layer, which collides like Default except with
    /// Characters, so a character controller passes through instead of snagging or stepping up. Items, ragdolls and
    /// projectiles still meet them, and clicks don't use physics. (A collider's own <see cref="Collider.excludeLayers"/>
    /// doesn't work here: a CharacterController's move ignores the other collider's overrides.) Idempotent; run from
    /// <b>SS3D → Rendering → Run Content Prefab Recipes</b>. Lives in the Systems assembly so the audit test can read
    /// <see cref="Drift"/>.
    /// </summary>
    public static class WalkThroughFixtureRecipe
    {
        public const string CharactersLayer = "Characters";

        public const string LayerName = "WalkThrough";

        /// <summary>Folders whose tile prefabs are walked through.</summary>
        public static readonly string[] Folders =
        {
            "Assets/Content/WorldObjects/Structures/Pipes",
            "Assets/Content/WorldObjects/Furniture/Machines/Atmospherics",
            "Assets/Content/WorldObjects/Furniture/Generic/Seats/Chairs",
        };

        public static int SetupAll()
        {
            int layer = LayerMask.NameToLayer(LayerName);
            int changed = 0;
            foreach (string path in PrefabPaths())
            {
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    bool dirty = false;
                    foreach (Collider collider in SolidColliders(root))
                    {
                        if (collider.gameObject.layer != layer)
                        {
                            collider.gameObject.layer = layer;
                            dirty = true;
                        }
                    }

                    if (dirty)
                    {
                        PrefabUtility.SaveAsPrefabAsset(root, path);
                        changed++;
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            return changed;
        }

        /// <summary>Walk-through prefabs with a solid collider that still stops characters.</summary>
        public static List<string> Drift()
        {
            int layer = LayerMask.NameToLayer(LayerName);
            var drift = new List<string>();
            foreach (string path in PrefabPaths())
            {
                GameObject root = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                foreach (Collider collider in SolidColliders(root))
                {
                    if (collider.gameObject.layer != layer)
                    {
                        drift.Add($"{path} ({collider.name}) is on {LayerMask.LayerToName(collider.gameObject.layer)}, not {LayerName}");
                    }
                }
            }

            return drift;
        }

        /// <summary>Tile prefabs (a <see cref="PlacedTileObject"/> on the root) under <see cref="Folders"/>.</summary>
        public static List<string> PrefabPaths()
        {
            var paths = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", Folders))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab != null && prefab.GetComponent<PlacedTileObject>() != null)
                {
                    paths.Add(path);
                }
            }

            paths.Sort(System.StringComparer.Ordinal);
            return paths;
        }

        private static IEnumerable<Collider> SolidColliders(GameObject root)
        {
            foreach (Collider collider in root.GetComponentsInChildren<Collider>(true))
            {
                if (!collider.isTrigger && collider is not CharacterController)
                {
                    yield return collider;
                }
            }
        }
    }
}
#endif
