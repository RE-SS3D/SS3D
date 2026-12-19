using SS3D.Data.Management;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Data.Persistence
{
    /// <summary>Where a station map comes from (2026-12_map-lifecycle.md, Map classes).</summary>
    public enum MapClass : byte
    {
        /// <summary>A file the manifest doesn't list: a map someone made or imported.</summary>
        User = 0,
        /// <summary>An official playable station.</summary>
        Station = 1,
        /// <summary>An official map for developers, hidden from lists until Show dev maps is ticked.</summary>
        Dev = 2,
        /// <summary>A name that was once official and no longer ships. It has no file.</summary>
        Retired = 3,
    }

    /// <summary>A map as a picker shows it. <see cref="Name"/> is the template name a load or a selection uses.</summary>
    public struct MapListing
    {
        public string Name;
        public string Label;
        public MapClass Class;
    }

    /// <summary>One line of <c>maps.json</c>. A retired entry has no <see cref="file"/> or <see cref="name"/>.</summary>
    [Serializable]
    public sealed class MapManifestEntry
    {
        /// <summary>Stable identity: lowercase, never reused, kept across file and display renames.</summary>
        public string id;
        public string file;
        public string name;
        public string @class;

        public MapClass Class => MapManifest.ParseClass(@class) ?? MapClass.User;

        /// <summary>The template name the game loads it by: the file name without <c>.json</c>.</summary>
        public string TemplateName => string.IsNullOrEmpty(file) ? "" : file.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? file[..^5] : file;
    }

    /// <summary>
    /// The hand-edited list of official maps committed beside them as <c>StationTemplates/maps.json</c>: which files are
    /// official stations, which are dev maps and which names are retired. Ownership comes from this list, never from a
    /// map file. Any file the list doesn't name is a user map.
    /// </summary>
    [Serializable]
    public sealed class MapManifest
    {
        /// <summary>The manifest's name in the maps folder. No map can be saved under it.</summary>
        public const string FileName = "maps";

        /// <summary>The <see cref="MapManifestEntry.id"/> a server plays when nothing else picks a map.</summary>
        public string @default;
        public MapManifestEntry[] maps = Array.Empty<MapManifestEntry>();

        public static bool IsManifest(string templateName) =>
            string.Equals(templateName, FileName, StringComparison.OrdinalIgnoreCase);

        // Updaters from before the official map list refuse a release without StationTemplates/ministation.json, so a
        // release ships a placeholder under that retired name (Tools/maps/manifest.py, UPDATER_PLACEHOLDER).
        private const string PlaceholderKey = "\"ss3dPlaceholder\"";
        private const long PlaceholderMaxBytes = 4096;

        /// <summary>A file a release ships only so older updaters accept it. It is not a map, so no list shows it.</summary>
        public static bool IsPlaceholder(string fullPath)
        {
            var info = new System.IO.FileInfo(fullPath);
            return info.Exists && info.Length <= PlaceholderMaxBytes && System.IO.File.ReadAllText(fullPath).Contains(PlaceholderKey);
        }

        public static MapClass? ParseClass(string value) => value switch
        {
            "station" => MapClass.Station,
            "dev" => MapClass.Dev,
            "retired" => MapClass.Retired,
            _ => null,
        };

        /// <summary>The manifest beside the maps. An install without one has no official maps: every file is a user map.</summary>
        public static MapManifest Load()
        {
            return LocalStorage.TryReadRaw(PersistencePaths.MapManifest, out string json) ? Parse(json) : new MapManifest();
        }

        public static MapManifest Parse(string json)
        {
            MapManifest manifest = null;
            try
            {
                manifest = string.IsNullOrWhiteSpace(json) ? null : JsonUtility.FromJson<MapManifest>(json);
            }
            catch (ArgumentException)
            {
                manifest = null;
            }

            manifest ??= new MapManifest();
            manifest.maps ??= Array.Empty<MapManifestEntry>();
            manifest.maps = manifest.maps.Where(entry => entry != null).ToArray();
            return manifest;
        }

        /// <summary>The shipped entry whose file is <paramref name="templateName"/>, else null. Retired entries have no file.</summary>
        public MapManifestEntry Find(string templateName)
        {
            return maps.FirstOrDefault(entry => entry.Class is MapClass.Station or MapClass.Dev
                && string.Equals(entry.TemplateName, templateName, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Station or dev when the manifest ships this file; otherwise a user map, including a kept copy of a retired one.</summary>
        public MapClass ClassOf(string templateName) => Find(templateName)?.Class ?? MapClass.User;

        /// <summary>The template name of <see cref="@default"/>, or null when it names no shipped station.</summary>
        public string DefaultTemplate =>
            maps.FirstOrDefault(entry => entry.Class == MapClass.Station && entry.id == @default)?.TemplateName;

        /// <summary>The maps a picker offers, official stations first, then dev maps, then user maps, each by name.</summary>
        public IReadOnlyList<MapListing> Classify(IEnumerable<string> templateNames)
        {
            return templateNames
                .Where(templateName => !IsManifest(templateName))
                .Select(templateName =>
                {
                    MapManifestEntry entry = Find(templateName);
                    return new MapListing
                    {
                        Name = templateName,
                        Label = string.IsNullOrEmpty(entry?.name) ? templateName : entry.name,
                        Class = entry?.Class ?? MapClass.User,
                    };
                })
                .OrderBy(listing => SortOrder(listing.Class))
                .ThenBy(listing => listing.Label, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>
        /// What is wrong with the manifest itself, one line per problem; empty when it is valid. Whether its files exist
        /// is the caller's check, because only the caller knows the folder.
        /// </summary>
        public IReadOnlyList<string> Problems()
        {
            var problems = new List<string>();
            var ids = new HashSet<string>();
            var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (MapManifestEntry entry in maps)
            {
                string id = entry.id ?? "";
                if (id.Length == 0 || id != id.ToLowerInvariant() || id.Any(char.IsWhiteSpace))
                    problems.Add($"id \"{id}\" must be lowercase with no spaces");
                if (!ids.Add(id))
                    problems.Add($"id \"{id}\" is listed twice");

                MapClass? mapClass = ParseClass(entry.@class);
                if (mapClass == null)
                {
                    problems.Add($"{id}: class \"{entry.@class}\" is not station, dev or retired");
                    continue;
                }

                if (mapClass == MapClass.Retired)
                {
                    if (!string.IsNullOrEmpty(entry.file))
                        problems.Add($"{id}: a retired map has no file");
                    continue;
                }

                if (string.IsNullOrEmpty(entry.file) || !entry.file.EndsWith(".json", StringComparison.Ordinal))
                    problems.Add($"{id}: needs a .json file");
                else if (!files.Add(entry.file))
                    problems.Add($"{id}: file {entry.file} is listed twice");
                else if (IsManifest(entry.TemplateName))
                    problems.Add($"{id}: {entry.file} is the manifest's own name");
                if (string.IsNullOrWhiteSpace(entry.name))
                    problems.Add($"{id}: needs a display name");
            }

            if (DefaultTemplate == null)
                problems.Add($"default \"{@default}\" is not a station in the list");
            return problems;
        }

        private static int SortOrder(MapClass mapClass) => mapClass switch
        {
            MapClass.Station => 0,
            MapClass.Dev => 1,
            _ => 2,
        };
    }

    /// <summary>
    /// Show dev maps: off by default and remembered per viewer, like the editor's other list preferences. It hides dev
    /// maps from lists; it never stops a server loading one (<c>-map=disposaltest</c>).
    /// </summary>
    public static class DevMapsPreference
    {
        private const string PrefsKey = "ShowDevMaps";

        public static event Action Changed;

        public static bool Show
        {
            get => PlayerPrefs.GetInt(PrefsKey, 0) != 0;
            set
            {
                if (value == Show) return;
                PlayerPrefs.SetInt(PrefsKey, value ? 1 : 0);
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }

        /// <summary>Whether a list shows this map: dev maps only when ticked, but always the one that is selected.</summary>
        public static bool Lists(MapListing listing, string selected = null) =>
            listing.Class != MapClass.Dev || Show || string.Equals(listing.Name, selected, StringComparison.OrdinalIgnoreCase);
    }
}
