#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Furniture.Editor
{
    /// <summary>
    /// Every sliding airlock (a door tile whose prefab has <c>LeftDoor</c> and <c>RightDoor</c> leaves: each skin's
    /// single and double door, solid and glass) gets a <see cref="DoorwayClip"/> over its doorway, and its leaves move
    /// onto the <c>*Doorway</c> copies of their materials, so a leaf vanishes at the doorway's edge instead of showing
    /// through whatever stands beside the door. The box covers the door's tiles across the slide (the tile's
    /// <see cref="TileObjectSo.width"/>); it is set when the clip is added, and again only when it no longer holds the
    /// shut leaves (a double rebuilt from the single Civilian door), so a box tuned on a prefab stays. Run by
    /// <c>AirlockSkinSetup.Run</c> after it rebuilds the skins, and by SS3D → Rendering → Run Content Prefab Recipes.
    /// Tier B recipe, no MenuItem of its own. Lives in the Systems assembly so the audit test can read <see cref="Drift"/>.
    /// </summary>
    public static class AirlockDoorwayClipRecipe
    {
        private const string TileRoot = "Assets/Content/Data/TileMap/Resources";

        public const string MaterialFolder = "Assets/Content/WorldObjects/World/Materials/";

        /// <summary>Each leaf material and its copy with Doorway Clip on, in <see cref="MaterialFolder"/>.</summary>
        public static readonly (string Source, string Doorway)[] MaterialPairs =
        {
            ("Palette", "PaletteDoorway"),
            ("PaletteEmission", "PaletteEmissionDoorway"),
            ("PaletteGlass", "PaletteGlassDoorway"),
            ("GenericShadeless", "GenericShadelessDoorway"),
        };

        /// <summary>The box's middle height, height and depth: room for the whole leaf above, below, in front and behind.</summary>
        private const float BoxMiddleY = 1f;
        private const float BoxHeight = 3f;
        private const float BoxDepth = 1f;

        /// <summary>How far a shut leaf may reach past its box (its mesh bounds are a little loose).</summary>
        private const float Tolerance = 0.01f;

        private static readonly string[] Leaves = { "LeftDoor", "RightDoor" };

        /// <summary>Sets up every sliding airlock; returns how many prefabs changed.</summary>
        public static int SetupAll()
        {
            Dictionary<Material, Material> doorwayOf = DoorwayMaterials();
            int changed = 0;
            foreach ((string path, int width) in Doors())
            {
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (!Setup(root, width, doorwayOf))
                        continue;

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

        /// <summary>One line per sliding airlock that isn't set up as <see cref="SetupAll"/> would leave it; empty when current.</summary>
        public static List<string> Drift()
        {
            List<string> drift = new();
            List<(string Path, int Width)> doors = Doors().ToList();
            if (doors.Count == 0)
                drift.Add("No door tile has a sliding airlock prefab");

            foreach ((string path, int _) in doors)
            {
                GameObject prefab = DB.LoadAssetAtPath<GameObject>(path);
                if (!prefab.TryGetComponent(out DoorwayClip clip))
                {
                    drift.Add($"{path}: no DoorwayClip");
                    continue;
                }

                List<Renderer> leaves = LeafRenderers(prefab);
                if (!leaves.All(renderer => clip.Renderers.Contains(renderer)))
                    drift.Add($"{path}: DoorwayClip doesn't list every leaf renderer");

                foreach (Renderer renderer in leaves)
                {
                    foreach (Material material in renderer.sharedMaterials)
                    {
                        if (material == null || !material.IsKeywordEnabled(DoorwayClip.Keyword))
                            drift.Add($"{path}: {renderer.name} draws {(material != null ? material.name : "nothing")}, not a Doorway material");
                    }
                }

                if (!Holds(clip.Center, clip.Size, LeafBounds(prefab, leaves)))
                    drift.Add($"{path}: the doorway box cuts into the shut leaves");
            }

            return drift;
        }

        /// <summary>Every door tile's prefab with sliding leaves, and how many tiles wide the door is.</summary>
        private static IEnumerable<(string Path, int Width)> Doors()
        {
            SortedDictionary<string, int> doors = new();
            foreach (string guid in DB.FindAssets("t:TileObjectSo", new[] { TileRoot }))
            {
                TileObjectSo tile = DB.LoadAssetAtPath<TileObjectSo>(DB.GUIDToAssetPath(guid));
                if (tile == null || tile.genericType != TileObjectGenericType.Door || tile.PrefabAsset == null || string.IsNullOrEmpty(tile.PrefabAsset.Id))
                    continue;

                string path = DB.GUIDToAssetPath(tile.PrefabAsset.Id);
                GameObject prefab = string.IsNullOrEmpty(path) ? null : DB.LoadAssetAtPath<GameObject>(path);
                if (prefab != null && Leaves.All(leaf => prefab.transform.Find(leaf) != null && prefab.transform.Find(leaf).TryGetComponent(out MeshRenderer _)))
                    doors[path] = Mathf.Max(1, tile.width);
            }

            return doors.Select(door => (door.Key, door.Value));
        }

        private static bool Setup(GameObject root, int width, Dictionary<Material, Material> doorwayOf)
        {
            bool changed = false;
            List<Renderer> leaves = LeafRenderers(root);
            foreach (Renderer renderer in leaves)
            {
                Material[] slots = renderer.sharedMaterials;
                bool swapped = false;
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] != null && doorwayOf.TryGetValue(slots[i], out Material doorway))
                    {
                        slots[i] = doorway;
                        swapped = true;
                    }
                }

                if (swapped)
                {
                    renderer.sharedMaterials = slots;
                    changed = true;
                }
            }

            bool added = !root.TryGetComponent(out DoorwayClip clip);
            if (added)
            {
                clip = root.AddComponent<DoorwayClip>();
                changed = true;
            }

            SerializedObject serialized = new(clip);
            SerializedProperty renderers = serialized.FindProperty("_renderers");
            if (renderers.arraySize != leaves.Count || !leaves.All(leaf => clip.Renderers.Contains(leaf)))
            {
                renderers.arraySize = leaves.Count;
                for (int i = 0; i < leaves.Count; i++)
                    renderers.GetArrayElementAtIndex(i).objectReferenceValue = leaves[i];
                changed = true;
            }

            // The door covers its anchor tile and, when wider, the tiles toward its local -X (TileObjectSo.GetGridOffsetList).
            if (added || !Holds(clip.Center, clip.Size, LeafBounds(root, leaves)))
            {
                serialized.FindProperty("_center").vector3Value = new Vector3(-(width - 1) * 0.5f, BoxMiddleY, 0f);
                serialized.FindProperty("_size").vector3Value = new Vector3(width, BoxHeight, BoxDepth);
                changed = true;
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
            return changed;
        }

        /// <summary>The leaves and what is drawn on them in the prefab (the indicator panels).</summary>
        private static List<Renderer> LeafRenderers(GameObject root)
        {
            List<Renderer> renderers = new();
            foreach (string leaf in Leaves)
            {
                Transform transform = root.transform.Find(leaf);
                if (transform != null)
                    renderers.AddRange(transform.GetComponentsInChildren<Renderer>(true));
            }

            return renderers;
        }

        /// <summary>The shut leaves' mesh bounds in the door root's space (the prefab is saved shut).</summary>
        private static Bounds LeafBounds(GameObject root, List<Renderer> leaves)
        {
            Bounds bounds = default;
            bool any = false;
            Matrix4x4 toRoot = root.transform.worldToLocalMatrix;
            foreach (Renderer renderer in leaves)
            {
                Mesh mesh = null;
                if (renderer is SkinnedMeshRenderer skinned)
                    mesh = skinned.sharedMesh;
                else if (renderer.TryGetComponent(out MeshFilter filter))
                    mesh = filter.sharedMesh;

                if (mesh == null)
                    continue;

                Matrix4x4 meshToRoot = toRoot * renderer.transform.localToWorldMatrix;
                Bounds local = mesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 sign = new((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f);
                    Vector3 point = meshToRoot.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents, sign));
                    if (!any)
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        bounds.Encapsulate(point);
                    }
                }
            }

            return bounds;
        }

        private static bool Holds(Vector3 center, Vector3 size, Bounds leaves)
        {
            Vector3 half = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) * 0.5f + Vector3.one * Tolerance;
            Vector3 min = center - half;
            Vector3 max = center + half;
            return leaves.min.x >= min.x && leaves.min.y >= min.y && leaves.min.z >= min.z
                && leaves.max.x <= max.x && leaves.max.y <= max.y && leaves.max.z <= max.z;
        }

        /// <summary>Source material → its Doorway copy. A leaf already on a copy isn't in it, so a rerun leaves it be.</summary>
        private static Dictionary<Material, Material> DoorwayMaterials()
        {
            Dictionary<Material, Material> doorwayOf = new();
            foreach ((string source, string doorway) in MaterialPairs)
            {
                Material from = DB.LoadAssetAtPath<Material>(MaterialFolder + source + ".mat");
                Material to = DB.LoadAssetAtPath<Material>(MaterialFolder + doorway + ".mat");
                if (from == null || to == null)
                {
                    Debug.LogError($"[AirlockDoorwayClipRecipe] Missing {MaterialFolder}{(from == null ? source : doorway)}.mat");
                    continue;
                }

                doorwayOf[from] = to;
            }

            return doorwayOf;
        }
    }
}
#endif
