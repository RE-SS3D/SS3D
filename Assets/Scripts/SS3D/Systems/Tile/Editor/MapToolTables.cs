#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SS3D.Data.Persistence;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// The two tables the Python map tools (Tools/maps: mapdiff, mapmerge) read instead of Unity
    /// (2026-12_map-lifecycle.md, Semantic diff and merge): <c>asset_layers.json</c>, each tile asset's layer and
    /// footprint by prefab id (a saved tile object doesn't record its layer), and <c>schema_fields.json</c>,
    /// <see cref="SchemaHistory"/>. Lives in the Systems assembly so the EditMode drift test can compare the committed
    /// files against it.
    /// </summary>
    public static class MapToolTables
    {
        public const string AssetLayersPath = "Tools/maps/asset_layers.json";
        public const string SchemaFieldsPath = "Tools/maps/schema_fields.json";

        // The layers that hold one object per side of a cell, so the map tools merge each side on its own.
        private static readonly TileLayer[] WallMountLayers = { TileLayer.WallMountHigh, TileLayer.WallMountLow, TileLayer.GlassPane };

        /// <summary>The project root, where the paths above start.</summary>
        public static string ProjectRoot => Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, ".."));

        [MenuItem("SS3D/Maps/Regenerate Map Tool Tables")]
        public static void Regenerate()
        {
            File.WriteAllText(Path.Combine(ProjectRoot, AssetLayersPath), BuildAssetLayers());
            File.WriteAllText(Path.Combine(ProjectRoot, SchemaFieldsPath), BuildSchemaFields());
            Debug.Log($"Wrote {AssetLayersPath} and {SchemaFieldsPath}.");
        }

        /// <summary>
        /// Every tile asset the game loads (<c>Resources</c>, as <see cref="TileResourceLoader"/> does) by prefab id:
        /// name, layer, and the <see cref="TileObjectSo.width"/> and <see cref="TileObjectSo.height"/> that
        /// <see cref="TileObjectSo.GetGridOffsetList"/> turns into a footprint. One asset per line, ordinal id order.
        /// An id two assets share keeps the first, as the loader does.
        /// </summary>
        public static string BuildAssetLayers()
        {
            var assets = new SortedDictionary<string, TileObjectSo>(StringComparer.Ordinal);
            foreach (TileObjectSo asset in Resources.LoadAll<TileObjectSo>("")
                         .OrderBy(asset => AssetDatabase.GetAssetPath(asset), StringComparer.Ordinal))
            {
                string id = SavedAssetLookup.IdOf(asset);
                if (!string.IsNullOrEmpty(id))
                    assets.TryAdd(id, asset);
            }

            var json = new StringBuilder();
            json.Append("{\n");
            json.Append("  \"layers\": [")
                .Append(string.Join(", ", ((TileLayer[])Enum.GetValues(typeof(TileLayer))).Select(layer => Quote(layer.ToString()))))
                .Append("],\n");
            json.Append("  \"wallMountLayers\": [").Append(string.Join(", ", WallMountLayers.Select(layer => Quote(layer.ToString()))))
                .Append("],\n");
            json.Append("  \"assets\": {\n");
            int index = 0;
            foreach ((string id, TileObjectSo asset) in assets)
            {
                json.Append("    ").Append(Quote(id)).Append(": {\"name\": ").Append(Quote(asset.NameString))
                    .Append(", \"layer\": ").Append(Quote(asset.layer.ToString()))
                    .Append(", \"width\": ").Append(asset.width)
                    .Append(", \"height\": ").Append(asset.height).Append('}')
                    .Append(++index < assets.Count ? ",\n" : "\n");
            }

            json.Append("  }\n}\n");
            return json.ToString();
        }

        /// <summary><see cref="SchemaHistory.Changes"/>, one version per entry.</summary>
        public static string BuildSchemaFields()
        {
            var json = new StringBuilder();
            json.Append("{\n  \"versions\": [\n");
            for (int i = 0; i < SchemaHistory.Changes.Length; i++)
            {
                SchemaHistory.Change change = SchemaHistory.Changes[i];
                json.Append("    {\"version\": ").Append(change.Version)
                    .Append(", \"fields\": [").Append(string.Join(", ", change.Fields.Select(Quote))).Append(']')
                    .Append(", \"note\": ").Append(Quote(change.Note)).Append('}')
                    .Append(i < SchemaHistory.Changes.Length - 1 ? ",\n" : "\n");
            }

            json.Append("  ]\n}\n");
            return json.ToString();
        }

        private static string Quote(string text)
        {
            var quoted = new StringBuilder("\"");
            foreach (char c in text)
            {
                if (c == '"' || c == '\\')
                    quoted.Append('\\').Append(c);
                else if (c < ' ')
                    quoted.Append("\\u").Append(((int)c).ToString("x4"));
                else
                    quoted.Append(c);
            }

            return quoted.Append('"').ToString();
        }
    }
}
#endif
