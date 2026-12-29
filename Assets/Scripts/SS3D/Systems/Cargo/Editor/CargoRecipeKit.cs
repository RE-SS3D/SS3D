#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Cargo.Editor
{
    /// <summary>
    /// Shared steps of the cargo recipes: registering a prefab in the Items database (items and machines both live
    /// there), its tile-map asset, material and mesh helpers, and the generated <c>Items.cs</c> constants.
    /// </summary>
    public static class CargoRecipeKit
    {
        public const string ItemsConstantsPath = "Assets/Scripts/SS3D/Data/Generated/Items.cs";

        private const string ReferenceFolder = "Assets/Content/Data/ObjectAssetReferences/";
        private const string ItemsDatabasePath = "Assets/Content/Data/Databases/Items.asset";
        private const string PaletteMaterialPath = "Assets/Content/WorldObjects/World/Materials/Palette.mat";
        private const string EmissionMaterialPath = "Assets/Content/WorldObjects/World/Materials/PaletteEmission.mat";
        private const string GlassMaterialPath = "Assets/Content/WorldObjects/World/Materials/PaletteGlass.mat";

        /// <summary>An existing object reference (an item the game already has), by asset name.</summary>
        public static ObjectAssetReference LoadReference(string name)
        {
            ObjectAssetReference reference = DB.LoadAssetAtPath<ObjectAssetReference>(ReferenceFolder + name + ".asset");
            if (reference == null)
            {
                throw new InvalidOperationException($"No object reference named '{name}' under {ReferenceFolder}");
            }

            return reference;
        }

        /// <summary>
        /// Copies <paramref name="templatePath"/> to <paramref name="prefabPath"/> once and registers the copy: its
        /// <see cref="ObjectAssetReference"/>, the Items database row and the Addressables entry named
        /// <paramref name="name"/>. Safe to rerun.
        /// </summary>
        public static ObjectAssetReference RegisterPrefab(string templatePath, string prefabPath, string name)
        {
            ObjectAssetReference reference = ImportedItemPrefab.EnsurePrefab(templatePath, prefabPath, name);
            Register(reference, prefabPath, name);
            return reference;
        }

        /// <summary>Items database row and Addressables entry for an already-built prefab.</summary>
        public static void Register(ObjectAssetReference reference, string prefabPath, string name)
        {
            global::SS3D.Data.AssetDatabases.AssetDatabase database =
                DB.LoadAssetAtPath<global::SS3D.Data.AssetDatabases.AssetDatabase>(ItemsDatabasePath);
            AddressableAssetSettingsDefaultObject.Settings.CreateOrMoveEntry(reference.Id, database.AssetGroup).address = name;
            database.Assets[reference.Id] = DB.LoadAssetAtPath<GameObject>(prefabPath);
            EditorUtility.SetDirty(database);
            EditorUtility.SetDirty(reference);
        }

        /// <summary>The map editor / station JSON asset for a placeable prefab (one tile, on <paramref name="layer"/>).</summary>
        public static TileObjectSo EnsureTileObject(string assetPath, ObjectAssetReference reference, TileLayer layer, float placementYOffset)
        {
            TileObjectSo tile = ImportedItemPrefab.EnsureAsset<TileObjectSo>(assetPath);
            tile.PrefabAsset = reference;
            tile.layer = layer;
            tile.width = 1;
            tile.height = 1;
            tile.placementYOffset = placementYOffset;
            EditorUtility.SetDirty(tile);
            return tile;
        }

        public static Material PaletteMaterial() => DB.LoadAssetAtPath<Material>(PaletteMaterialPath);

        /// <summary>The game's material for a source-file material slot, by its Blender name.</summary>
        public static Material[] GameMaterials(Material[] sourceMaterials, Material screen)
        {
            Material palette = PaletteMaterial();
            Material emission = DB.LoadAssetAtPath<Material>(EmissionMaterialPath);
            Material glass = DB.LoadAssetAtPath<Material>(GlassMaterialPath);
            return sourceMaterials.Select(source =>
            {
                string name = source != null ? source.name : string.Empty;
                if (name.Contains("Glass")) return glass;
                if (name.Contains("Screen")) return screen;
                if (name.Contains("Emission")) return emission;
                return palette;
            }).ToArray();
        }

        /// <summary>
        /// Prepares a copy of a placeable machine prefab: drops its child objects and every component whose type name is
        /// not in <paramref name="keepTypeNames"/> (Transform is always kept). Last-added components go first, so a
        /// component that needs an earlier one goes before it.
        /// </summary>
        public static void StripTo(GameObject root, params string[] keepTypeNames)
        {
            foreach (Transform child in root.transform.Cast<Transform>().ToArray())
            {
                UnityEngine.Object.DestroyImmediate(child.gameObject);
            }

            // Unity won't destroy a component another one still [RequireComponent]s, so a single pass can leave
            // some behind (the vending template's MachinePowerConsumer survived the first run). Repeat until a pass
            // removes nothing.
            HashSet<string> keep = new(keepTypeNames) { nameof(Transform) };
            for (int pass = 0; pass < 8; pass++)
            {
                bool removed = false;
                Component[] components = root.GetComponents<Component>();
                for (int i = components.Length - 1; i >= 0; i--)
                {
                    if (components[i] != null && !keep.Contains(components[i].GetType().Name))
                    {
                        UnityEngine.Object.DestroyImmediate(components[i], true);
                        removed = true;
                    }
                }

                if (!removed)
                {
                    break;
                }
            }
        }

        /// <summary>
        /// Draws <paramref name="mesh"/> on <paramref name="root"/> itself. The template may draw its own on a child, which
        /// <see cref="StripTo"/> dropped, so its root need not have a renderer.
        /// </summary>
        public static MeshRenderer SetMesh(GameObject root, Mesh mesh, Material[] materials)
        {
            if (!root.TryGetComponent(out MeshFilter filter)) filter = root.AddComponent<MeshFilter>();
            if (!root.TryGetComponent(out MeshRenderer renderer)) renderer = root.AddComponent<MeshRenderer>();
            filter.sharedMesh = mesh;
            renderer.sharedMaterials = materials;
            return renderer;
        }

        /// <summary>A URP Lit material with a flat colour and optional emission, created once and updated on reruns.</summary>
        public static Material FlatMaterial(string path, Color color, Color? emission)
        {
            Material material = DB.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                DB.CreateAsset(material, path);
            }

            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.25f);
            if (emission.HasValue)
            {
                // URP's material validation drops _EMISSION unless a GI flag is set: with None, the lock lights went
                // dark the next time Unity validated them (an inspector, a reimport). Realtime, as Monitor.mat.
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", emission.Value);
            }

            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>
        /// Adds (or updates) <c>public const string Name = "id";</c> lines in the generated <c>Items.cs</c>, keeping its
        /// name order and line endings. The repo's codegen rewrites far more than it should (data-codegen map,
        /// Pitfalls), so the lines this feature needs are written directly. Unity recompiles when it next refreshes.
        /// </summary>
        public static void WriteItemConstants(IEnumerable<(string Name, string Id)> entries)
        {
            string path = Path.GetFullPath(ItemsConstantsPath);
            string text = File.ReadAllText(path);
            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            List<string> lines = text.Split(new string[] { newline }, StringSplitOptions.None).ToList();
            Regex constant = new(@"^\s*public const string (\w+) = ""([0-9a-f]+)"";\s*$");
            bool changed = false;

            foreach ((string name, string id) in entries)
            {
                string line = $"        public const string {name} = \"{id}\";";
                int existing = lines.FindIndex(l => constant.Match(l) is { Success: true } m && m.Groups[1].Value == name);
                if (existing >= 0)
                {
                    if (lines[existing] != line)
                    {
                        lines[existing] = line;
                        changed = true;
                    }

                    continue;
                }

                int insertAt = lines.FindIndex(l => constant.Match(l) is { Success: true } m
                    && string.Compare(m.Groups[1].Value, name, StringComparison.OrdinalIgnoreCase) > 0);
                if (insertAt < 0)
                {
                    // After the last constant.
                    insertAt = lines.FindLastIndex(l => constant.IsMatch(l)) + 1;
                }

                lines.Insert(insertAt, line);
                changed = true;
            }

            if (changed)
            {
                File.WriteAllText(path, string.Join(newline, lines));
            }
        }
    }
}
#endif
