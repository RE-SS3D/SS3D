using System;
using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile.MapEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Every item prefab in the game, for the modes that set one up at a time. Each is filed under the map editor's item
    /// categories (Tools, Clothing, Weapons...), as the same folders under <c>Items/</c> file it there, and filtered by a
    /// search of the name and by category.
    /// </summary>
    internal sealed class ViewerItemCatalog
    {
        private readonly List<Entry> _all = new();
        private readonly List<Entry> _shown = new();
        private readonly List<MapEditorSubcategory> _categories = new();
        private string _filter = string.Empty;
        private MapEditorSubcategory? _category;

        /// <summary>One item prefab.</summary>
        internal sealed class Entry
        {
            internal GameObject Prefab;
            internal string Name;
            /// <summary>Where the prefab sits in the project, without the file: "Items/Weapons".</summary>
            internal string Folder;
            internal string Path;
            /// <summary>The map editor item tab the item is filed under.</summary>
            internal MapEditorSubcategory Category;
            /// <summary>The folder it sits in under its category ("Engineering" for a wrench), empty when that is the category's own.</summary>
            internal string Detail;
            /// <summary>The hold the item has as the prefab is saved (what its own style, the table or its size make).</summary>
            internal HoldStyle Style;
        }

        /// <summary>The entries that match the search and the category, grouped by category in the map editor's tab order, then by name.</summary>
        internal IReadOnlyList<Entry> Shown => _shown;

        /// <summary>The categories that have items, in the map editor's tab order.</summary>
        internal IReadOnlyList<MapEditorSubcategory> Categories => _categories;

        /// <summary>Every item the catalog found.</summary>
        internal int Total => _all.Count;

        internal string Filter
        {
            get => _filter;
            set
            {
                if (_filter != value)
                {
                    _filter = value ?? string.Empty;
                    Refilter();
                }
            }
        }

        /// <summary>Only this category's items show; null shows them all.</summary>
        internal MapEditorSubcategory? CategoryFilter
        {
            get => _category;
            set
            {
                if (_category != value)
                {
                    _category = value;
                    Refilter();
                }
            }
        }

        /// <summary>The item a mode last worked on, so another opens on the same one.</summary>
        internal GameObject LastPicked { get; set; }

        /// <summary>The item <paramref name="step"/> places from <paramref name="prefab"/> among those the list shows, wrapping at the ends; null when it shows none.</summary>
        internal GameObject Next(GameObject prefab, int step)
        {
            if (_shown.Count == 0)
            {
                return null;
            }

            int current = IndexOfShown(prefab);
            return _shown[current < 0 ? 0 : (current + step + _shown.Count) % _shown.Count].Prefab;
        }

        /// <summary>How the map editor labels a category ("Food &amp; Drink").</summary>
        internal static string LabelOf(MapEditorSubcategory category) => MapEditorSubTabs.LabelOf(category);

        /// <summary>The category's position in the map editor's item tabs, for ordering.</summary>
        internal static int OrderOf(MapEditorSubcategory category) =>
            MapEditorSubTabs.TryGet(category, out MapEditorSubTab tab) ? tab.BuildOrder : int.MaxValue;

        /// <summary>How many items are filed under <paramref name="category"/>.</summary>
        internal int CountIn(MapEditorSubcategory category)
        {
            int count = 0;
            foreach (Entry entry in _all)
            {
                if (entry.Category == category)
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>Files the item prefabs of <paramref name="content"/>.</summary>
        internal void Load(ViewerContent content)
        {
            _all.Clear();
            Dictionary<string, string> mapEditorPaths = ReadMapEditorPaths();
            foreach (ViewerContent.Asset item in content.Items)
            {
                string filed = mapEditorPaths.TryGetValue(item.Prefab.name, out string path) ? path : null;
                _all.Add(Make(item.Prefab, FolderOf(item.Path), item.Path, filed));
            }

            _all.Sort(Compare);
            _categories.Clear();
            foreach (Entry entry in _all)
            {
                if (!_categories.Contains(entry.Category))
                {
                    _categories.Add(entry.Category);
                }
            }

            _categories.Sort((a, b) => OrderOf(a).CompareTo(OrderOf(b)));
            if (_category.HasValue && !_categories.Contains(_category.Value))
            {
                _category = null;
            }

            Refilter();
        }

        /// <summary>The entry for <paramref name="prefab"/> among all the items, or null.</summary>
        internal Entry Find(GameObject prefab)
        {
            foreach (Entry entry in _all)
            {
                if (entry.Prefab == prefab)
                {
                    return entry;
                }
            }

            return null;
        }

        /// <summary>The entries (all of them, whatever the search shows) in the order the list draws them.</summary>
        internal IReadOnlyList<Entry> All => _all;

        /// <summary>The position of <paramref name="prefab"/> among the entries that match the search, or -1.</summary>
        internal int IndexOfShown(GameObject prefab)
        {
            for (int i = 0; i < _shown.Count; i++)
            {
                if (_shown[i].Prefab == prefab)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>The item's category from the folder of its map editor asset (null when it has none), as the map editor files it.</summary>
        internal static MapEditorSubcategory CategoryOf(string mapEditorAssetPath) =>
            string.IsNullOrEmpty(mapEditorAssetPath) ? MapEditorSubcategory.Misc : MapEditorCatalogHeuristics.ClassifyItem(mapEditorAssetPath);

        /// <summary>The folder an item sits in under its category: "Engineering" for Items/Functional/Tools/Engineering/Wrench; empty when it sits in the category's own folder or has no folder.</summary>
        internal static string DetailOf(string folderPath, MapEditorSubcategory category)
        {
            if (string.IsNullOrEmpty(folderPath))
            {
                return string.Empty;
            }

            string last = folderPath.Substring(folderPath.LastIndexOf('/') + 1);
            string label = LabelOf(category);
            return string.Equals(last, label, StringComparison.OrdinalIgnoreCase) || string.Equals(last, category.ToString(), StringComparison.OrdinalIgnoreCase)
                || last == "Items" || last == "Functional" || last == "Generic"
                    ? string.Empty
                    : last;
        }

        private static Entry Make(GameObject prefab, string folder, string path, string mapEditorAssetPath)
        {
            MapEditorSubcategory category = CategoryOf(mapEditorAssetPath);
            Item item = prefab.GetComponent<Item>();
            HoldStyle own = prefab.TryGetComponent(out ItemHoldStyle style) ? style.Style : HoldStyle.Auto;
            return new Entry
            {
                Prefab = prefab,
                Name = prefab.name,
                Folder = folder,
                Path = path,
                Category = category,
                Detail = DetailOf(string.IsNullOrEmpty(mapEditorAssetPath) ? folder : FolderOfAsset(mapEditorAssetPath), category),
                Style = HoldStyles.Resolve(own, prefab.name, item != null ? item.SizeClass : SizeClass.Normal),
            };
        }

        private static string FolderOfAsset(string path)
        {
            int slash = path.LastIndexOf('/');
            return slash < 0 ? string.Empty : path.Substring(0, slash);
        }

        private static int Compare(Entry a, Entry b)
        {
            int byCategory = OrderOf(a.Category).CompareTo(OrderOf(b.Category));
            return byCategory != 0 ? byCategory : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        }

        private void Refilter()
        {
            _shown.Clear();
            foreach (Entry entry in _all)
            {
                if (_category.HasValue && entry.Category != _category.Value)
                {
                    continue;
                }

                if (_filter.Length == 0 || entry.Name.IndexOf(_filter, StringComparison.OrdinalIgnoreCase) >= 0
                    || entry.Detail.IndexOf(_filter, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _shown.Add(entry);
                }
            }
        }

        /// <summary>"Assets/Content/WorldObjects/Items/Weapons/Baton.prefab" as "Items/Weapons".</summary>
        private static string FolderOf(string path)
        {
            string folder = path.Substring(0, path.LastIndexOf('/'));
            const string root = ViewerContent.Root + "/WorldObjects/";
            return folder.StartsWith(root, StringComparison.Ordinal) ? folder.Substring(root.Length) : folder;
        }

        /// <summary>Each item prefab's name to the path of the map editor asset (<c>ItemObjectSo</c>) that spawns it, whose folder files it in a category.</summary>
        private static Dictionary<string, string> ReadMapEditorPaths()
        {
            Dictionary<string, string> paths = new(StringComparer.OrdinalIgnoreCase);
            foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:ItemObjectSo"))
            {
                string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
                SS3D.Systems.Tile.ItemObjectSo asset = UnityEditor.AssetDatabase.LoadAssetAtPath<SS3D.Systems.Tile.ItemObjectSo>(path);
                if (asset != null && asset.PrefabAsset != null)
                {
                    // Looked up by the prefab's name; the asset's own name is the fallback for one named differently.
                    paths.TryAdd(asset.PrefabAsset.name, path);
                    paths.TryAdd(asset.NameString, path);
                }
            }

            return paths;
        }
    }
}
