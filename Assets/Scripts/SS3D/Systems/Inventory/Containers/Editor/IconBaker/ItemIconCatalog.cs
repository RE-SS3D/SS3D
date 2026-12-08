#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>One Item prefab as the icon baker lists it.</summary>
    public sealed class ItemIconEntry
    {
        public string Path;
        public string Name;
        public string Category;

        /// <summary>The name split into capital words for the Disket labels: <c>EmergencyOxygenTank</c> → <c>EMERGENCY OXYGEN TANK</c>.</summary>
        public string DisplayName => ItemIconBake.FileStem(Name).Replace('-', ' ').ToUpperInvariant();
        public bool IsClothing;
        public bool IsVariant;

        /// <summary>Read at scan time and after the baker's own edits (<see cref="ItemIconCatalog.ReadIconState"/>).</summary>
        public bool IconRotationOverridden;

        /// <summary>The prefab carries a non-default <see cref="SS3D.Utils.IconFraming"/> (zoom or offset).</summary>
        public bool IconFramed;

        /// <summary>The icon differs from the default fit: the grid's corner mark.</summary>
        public bool IconCustomized => IconRotationOverridden || IconFramed;
    }

    /// <summary>
    /// Every Item prefab under <see cref="ItemRestPoseRecipe.ContentRoot"/>, sorted by name, each with a category for the
    /// baker's tabs: the folder under <c>WorldObjects/Items/</c> (Clothing, Weapons, Functional, Consumable), or the
    /// folder under <c>WorldObjects/</c> for the rest (Entities: body parts and organs).
    /// </summary>
    public static class ItemIconCatalog
    {
        public const string Other = "Other";

        private const string ItemsSegment = "WorldObjects/Items/";
        private const string WorldObjectsSegment = "WorldObjects/";

        public static List<ItemIconEntry> FindAll()
        {
            List<ItemIconEntry> entries = new();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { ItemRestPoseRecipe.ContentRoot }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null || !prefab.TryGetComponent(out Item item))
                {
                    continue;
                }

                entries.Add(new ItemIconEntry
                {
                    Path = path,
                    Name = System.IO.Path.GetFileNameWithoutExtension(path),
                    Category = CategoryOf(path),
                    IsClothing = prefab.TryGetComponent(out ClothingItemPresentation _),
                    IsVariant = PrefabUtility.GetPrefabAssetType(prefab) == PrefabAssetType.Variant,
                });
                ReadIconState(entries[^1], item);
            }

            entries.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            return entries;
        }

        /// <summary>Copies the item's icon rotation override and framing onto its entry.</summary>
        public static void ReadIconState(ItemIconEntry entry, Item item)
        {
            entry.IconRotationOverridden = item != null && item.OverridesIconRotation;
            entry.IconFramed = item != null && item.TryGetComponent(out SS3D.Utils.IconFraming framing) && !framing.IsDefault;
        }

        /// <summary>The tab a prefab path falls under (see the class summary).</summary>
        public static string CategoryOf(string path)
        {
            string normalized = path.Replace('\\', '/');
            string folder = FirstFolderAfter(normalized, ItemsSegment) ?? FirstFolderAfter(normalized, WorldObjectsSegment);
            return string.IsNullOrEmpty(folder) ? Other : folder;
        }

        /// <summary>The categories present, in a fixed order: the item folders first, then the rest by name.</summary>
        public static List<string> Categories(IEnumerable<ItemIconEntry> entries)
        {
            string[] preferred = { "Clothing", "Functional", "Consumable", "Weapons" };
            SortedSet<string> rest = new(StringComparer.OrdinalIgnoreCase);
            HashSet<string> present = new(StringComparer.OrdinalIgnoreCase);
            foreach (ItemIconEntry entry in entries)
            {
                present.Add(entry.Category);
            }

            List<string> ordered = new();
            foreach (string category in preferred)
            {
                if (present.Remove(category))
                {
                    ordered.Add(category);
                }
            }

            rest.UnionWith(present);
            ordered.AddRange(rest);
            return ordered;
        }

        /// <summary>
        /// The prefabs whose icon follows <paramref name="editedPath"/>: itself and every variant that inherits from it,
        /// at any depth.
        /// </summary>
        public static HashSet<string> SelfAndVariants(string editedPath, IEnumerable<ItemIconEntry> entries)
        {
            HashSet<string> affected = new() { editedPath };
            foreach (ItemIconEntry entry in entries)
            {
                if (!entry.IsVariant)
                {
                    continue;
                }

                GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(entry.Path);
                for (int depth = 0; source != null && depth < 16; depth++)
                {
                    source = PrefabUtility.GetCorrespondingObjectFromSource(source);
                    if (source != null && AssetDatabase.GetAssetPath(source) == editedPath)
                    {
                        affected.Add(entry.Path);
                        break;
                    }
                }
            }

            return affected;
        }

        private static string FirstFolderAfter(string path, string segment)
        {
            int start = path.IndexOf(segment, StringComparison.Ordinal);
            if (start < 0)
            {
                return null;
            }

            start += segment.Length;
            int end = path.IndexOf('/', start);
            return end < 0 ? Other : path.Substring(start, end - start);
        }
    }

    /// <summary>The baker's export settings, kept per user in EditorPrefs so a batch bake uses the window's choices.</summary>
    public static class ItemIconBakerPrefs
    {
        private const string Prefix = "SS3D.ItemIconBaker.";

        public static ItemIconBakeSettings Load()
        {
            ItemIconBakeSettings defaults = ItemIconBakeSettings.Default;
            return new ItemIconBakeSettings
            {
                Size = EditorPrefs.GetInt(Prefix + "Size", defaults.Size),
                Smoothing = EditorPrefs.GetInt(Prefix + "Smoothing", defaults.Smoothing),
                WornForms = EditorPrefs.GetBool(Prefix + "WornForms", defaults.WornForms),
                OutputFolder = EditorPrefs.GetString(Prefix + "OutputFolder", defaults.OutputFolder),
                Look = new ItemIconLook
                {
                    Shading = (ItemIconShading)Mathf.Clamp(EditorPrefs.GetInt(Prefix + "Shading", (int)defaults.Look.Shading), 0, 2),
                    Ambient = EditorPrefs.GetInt(Prefix + "Ambient", defaults.Look.Ambient),
                    Edges = EditorPrefs.GetInt(Prefix + "Edges", defaults.Look.Edges),
                    Outline = EditorPrefs.GetInt(Prefix + "Outline", defaults.Look.Outline),
                    OutlineWidth = EditorPrefs.GetInt(Prefix + "OutlineWidth", defaults.Look.OutlineWidth),
                    Sharpen = EditorPrefs.GetInt(Prefix + "Sharpen", defaults.Look.Sharpen),
                },
            };
        }

        public static void Save(ItemIconBakeSettings settings)
        {
            EditorPrefs.SetInt(Prefix + "Size", settings.Size);
            EditorPrefs.SetInt(Prefix + "Smoothing", settings.Smoothing);
            EditorPrefs.SetBool(Prefix + "WornForms", settings.WornForms);
            EditorPrefs.SetString(Prefix + "OutputFolder", settings.OutputFolder ?? ItemIconBake.DefaultOutputFolder);
            EditorPrefs.SetInt(Prefix + "Shading", (int)settings.Look.Shading);
            EditorPrefs.SetInt(Prefix + "Ambient", settings.Look.Ambient);
            EditorPrefs.SetInt(Prefix + "Edges", settings.Look.Edges);
            EditorPrefs.SetInt(Prefix + "Outline", settings.Look.Outline);
            EditorPrefs.SetInt(Prefix + "OutlineWidth", settings.Look.OutlineWidth);
            EditorPrefs.SetInt(Prefix + "Sharpen", settings.Look.Sharpen);
        }

        /// <summary>A folder inside the project is stored relative to it, so the setting survives a moved checkout.</summary>
        public static string ToProjectRelative(string folder)
        {
            string root = Path.GetFullPath(Directory.GetParent(Application.dataPath).FullName).Replace('\\', '/').TrimEnd('/') + "/";
            string full = Path.GetFullPath(folder).Replace('\\', '/');
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? full.Substring(root.Length) : full;
        }
    }
}
#endif
