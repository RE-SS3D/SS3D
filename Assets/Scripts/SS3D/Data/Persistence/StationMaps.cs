using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SS3D.Data.Persistence
{
    /// <summary>A station map file as <see cref="StationMaps"/> found it.</summary>
    public readonly struct StationMapFile
    {
        public StationMapFile(string reference, string name, string storePath, MapManifestEntry official)
        {
            Reference = reference;
            Name = name;
            StorePath = storePath;
            Official = official;
        }

        /// <summary>What settings, <c>-map=</c> and the editor pass around: the name, or <c>user:name</c> for a user map that shares an official map's name.</summary>
        public string Reference { get; }
        /// <summary>The file name without <c>.json</c>.</summary>
        public string Name { get; }
        /// <summary>The path under Data/ without <c>.json</c>, as <c>LocalStorage</c> and the persistence store take it.</summary>
        public string StorePath { get; }
        /// <summary>The manifest entry of an official map; null for a user map.</summary>
        public MapManifestEntry Official { get; }
        public bool IsOfficial => Official != null;
    }

    /// <summary>
    /// Finds station maps in the official folder and the user folders and says where a save goes (2026-12_map-lifecycle.md,
    /// Official and user storage). In a player build a save of an official map writes a user map of the same name
    /// (copy-on-write); in the Unity Editor official maps are saved in place, because programmers commit them.
    /// </summary>
    public sealed class StationMaps
    {
        /// <summary>Picks the user map when a name is both official and a user map: <c>-map=user:Firststation</c>.</summary>
        public const string UserPrefix = "user:";

        private readonly string _dataRoot;
        private readonly string _officialFolder;
        private readonly string _userFolder;
        private readonly bool _copyOnWrite;
        private readonly MapFileCache _files;

        /// <param name="files">Keeps what was read of each map file; without one, this object keeps it for its own life.</param>
        public StationMaps(string dataRoot, string officialFolder, string userFolder, bool copyOnWrite, MapManifest manifest,
            MapFileCache files = null)
        {
            _files = files ?? new MapFileCache();
            _dataRoot = dataRoot;
            _officialFolder = officialFolder;
            _userFolder = userFolder;
            _copyOnWrite = copyOnWrite;
            Manifest = manifest ?? new MapManifest();
        }

        /// <summary>This install's maps: the release layout in a player build, the repo's folders in the Unity Editor.</summary>
        public static StationMaps Current(MapFileCache files = null) => new(Paths.GetPath(GamePaths.Data, true),
            PersistencePaths.OfficialMaps, PersistencePaths.UserMaps, copyOnWrite: !UnityEngine.Application.isEditor,
            MapManifest.Load(), files);

        public MapManifest Manifest { get; }

        /// <summary>The full path of the folder new user maps are saved in.</summary>
        public string UserFolderPath => FullPath(_userFolder);

        public static bool IsUserReference(string reference) =>
            reference != null && reference.StartsWith(UserPrefix, StringComparison.OrdinalIgnoreCase);

        /// <summary>The file name a reference names, without <see cref="UserPrefix"/>.</summary>
        public static string NameOf(string reference) =>
            IsUserReference(reference) ? reference[UserPrefix.Length..] : reference ?? "";

        /// <summary>How a reference reads in a message: <c>"Firststation"</c>, or <c>your copy of "Firststation"</c>.</summary>
        public static string Describe(string reference) =>
            IsUserReference(reference) ? $"your copy of \"{NameOf(reference)}\"" : $"\"{reference}\"";

        /// <summary>How a reference reads as a label or at the start of a sentence: <c>Firststation</c>, or <c>Firststation (your copy)</c>.</summary>
        public static string Title(string reference) =>
            IsUserReference(reference) ? $"{NameOf(reference)} (your copy)" : reference ?? "";

        /// <summary>The full path of a map file.</summary>
        public string FullPathOf(StationMapFile file) => FullPath(file.StorePath) + ".json";

        /// <summary>
        /// Every map: the official maps the manifest ships, then the user maps. A user map found in more than one folder
        /// is the user folder's, then an unlisted file in the official folder's, then the legacy Tilemaps folder's.
        /// </summary>
        public IReadOnlyList<StationMapFile> Files()
        {
            var files = new List<StationMapFile>();
            foreach (MapManifestEntry entry in Manifest.maps.Where(entry => entry.Class is MapClass.Station or MapClass.Dev))
            {
                if (File.Exists(FullPath(OfficialStorePath(entry)) + ".json"))
                    files.Add(new StationMapFile(entry.TemplateName, entry.TemplateName, OfficialStorePath(entry), entry));
            }

            var userNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string folder in UserFolders())
            {
                foreach (string name in MapNamesIn(folder))
                {
                    if (userNames.Add(name))
                        files.Add(UserFile(folder, name));
                }
            }

            return files;
        }

        /// <summary>
        /// The map a reference names. A bare name or manifest <c>id</c> is the official map when one ships under it, else
        /// a user map; <c>user:name</c> is always a user map.
        /// </summary>
        public bool TryResolve(string reference, out StationMapFile file)
        {
            file = default;
            if (string.IsNullOrWhiteSpace(reference))
                return false;

            if (!IsUserReference(reference))
            {
                MapManifestEntry entry = Manifest.Find(reference)
                    ?? Manifest.maps.FirstOrDefault(candidate => candidate.Class is MapClass.Station or MapClass.Dev
                        && string.Equals(candidate.id, reference, StringComparison.OrdinalIgnoreCase));
                if (entry != null && File.Exists(FullPath(OfficialStorePath(entry)) + ".json"))
                {
                    file = new StationMapFile(entry.TemplateName, entry.TemplateName, OfficialStorePath(entry), entry);
                    return true;
                }
            }

            string name = NameOf(reference);
            foreach (string folder in UserFolders())
            {
                string match = MapNamesIn(folder).FirstOrDefault(candidate => string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                {
                    file = UserFile(folder, match);
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Where saving under <paramref name="reference"/> writes. An official map is saved in place in the Unity Editor and
        /// as a user map of the same name in a player build; a legacy Tilemaps map moves to the user folder; a new name is
        /// a new user map.
        /// </summary>
        public StationMapFile SaveTarget(string reference)
        {
            if (TryResolve(reference, out StationMapFile file))
            {
                if (file.IsOfficial)
                    return _copyOnWrite ? UserFile(_userFolder, file.Name) : file;
                if (!file.StorePath.StartsWith(PersistencePaths.LegacyTilemaps + "/", StringComparison.Ordinal))
                    return file;
            }

            return UserFile(_userFolder, NameOf(reference));
        }

        /// <summary>A reference in the form <see cref="Files"/> lists it, or the input when no map has that name.</summary>
        public string Canonical(string reference) => TryResolve(reference, out StationMapFile file) ? file.Reference : reference;

        /// <summary>
        /// The maps a picker offers: official stations, dev maps, then user maps, each by label. A user map copied from an
        /// official map reads "Firststation — your copy", plus "· based on an older official version" once the official
        /// file has changed since.
        /// </summary>
        public IReadOnlyList<MapListing> Listings()
        {
            return Files()
                .Select(file => new MapListing
                {
                    Name = file.Reference,
                    Label = file.IsOfficial ? file.Official.name : UserLabel(file),
                    Class = file.IsOfficial ? file.Official.Class : MapClass.User,
                })
                .OrderBy(listing => listing.Class switch { MapClass.Station => 0, MapClass.Dev => 1, _ => 2 })
                .ThenBy(listing => listing.Label, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>The sha256 of the official map with manifest <c>id</c> <paramref name="baseId"/> as installed, or null.</summary>
        public string OfficialSha256(string baseId)
        {
            MapManifestEntry entry = Manifest.maps.FirstOrDefault(candidate => candidate.id == baseId
                && candidate.Class is MapClass.Station or MapClass.Dev);
            if (entry == null)
                return null;
            return !string.IsNullOrEmpty(entry.sha256) ? entry.sha256 : _files.Sha256(FullPath(OfficialStorePath(entry)) + ".json");
        }

        /// <summary>Deletes a user map. Official maps are never deleted from the game.</summary>
        public bool TryDelete(string reference)
        {
            if (!TryResolve(reference, out StationMapFile file) || file.IsOfficial)
                return false;
            File.Delete(FullPathOf(file));
            return true;
        }

        /// <summary>Renames a user map in its folder. Official maps keep their names.</summary>
        public bool TryRename(string reference, string newName)
        {
            if (!TryResolve(reference, out StationMapFile file) || file.IsOfficial || TryResolve(newName, out _))
                return false;
            string folder = file.StorePath[..file.StorePath.LastIndexOf('/')];
            File.Move(FullPathOf(file), FullPath(folder + "/" + NameOf(newName)) + ".json");
            return true;
        }

        private string UserLabel(StationMapFile file)
        {
            MapLineage lineage = _files.Lineage(FullPathOf(file));
            MapManifestEntry origin = lineage == null ? null : Manifest.maps.FirstOrDefault(entry => entry.id == lineage.baseId);
            if (origin == null || string.IsNullOrEmpty(origin.name))
                return file.Name;

            string label = string.Equals(file.Name, origin.TemplateName, StringComparison.OrdinalIgnoreCase)
                ? $"{origin.name} — your copy"
                : $"{file.Name} — your copy of {origin.name}";
            string current = OfficialSha256(origin.id);
            return current != null && !string.Equals(current, lineage.baseSha256, StringComparison.OrdinalIgnoreCase)
                ? label + " · based on an older official version"
                : label;
        }

        private StationMapFile UserFile(string folder, string name)
        {
            string reference = Manifest.Find(name) != null ? UserPrefix + name : name;
            return new StationMapFile(reference, name, folder + "/" + name, null);
        }

        private string OfficialStorePath(MapManifestEntry entry) => _officialFolder + "/" + entry.TemplateName;

        // The official folder counts as a user folder for files the manifest doesn't ship: in the Unity Editor, maps saved
        // there before user maps had their own folder.
        private IEnumerable<string> UserFolders()
        {
            yield return _userFolder;
            yield return _officialFolder;
            yield return PersistencePaths.LegacyTilemaps;
        }

        private IEnumerable<string> MapNamesIn(string folder)
        {
            string fullFolder = FullPath(folder);
            if (!Directory.Exists(fullFolder))
                yield break;

            bool official = folder == _officialFolder;
            foreach (string path in Directory.GetFiles(fullFolder, "*.json").OrderBy(path => path, StringComparer.Ordinal))
            {
                string name = Path.GetFileNameWithoutExtension(path);
                if (MapManifest.IsManifest(name) || (official && Manifest.Find(name) != null) || MapManifest.IsPlaceholder(path))
                    continue;
                yield return name;
            }
        }

        private string FullPath(string storePath) => _dataRoot + storePath;
    }
}
