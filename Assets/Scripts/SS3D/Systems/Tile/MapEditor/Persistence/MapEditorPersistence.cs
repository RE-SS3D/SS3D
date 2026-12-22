using SS3D.Core;
using SS3D.Data.Management;
using SS3D.Data.Persistence;
using SS3D.Systems.Persistence;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SS3D.Systems.Tile.MapEditor.Persistence
{
    public sealed class MapEditorMapEntry
    {
        public string Name { get; init; }
        public string DisplayLabel { get; init; }
        public bool IsQuicksave { get; init; }
        /// <summary>Official station, dev map or user map, from the official map list.</summary>
        public MapClass Class { get; init; }
    }

    /// <summary>
    /// Abstracts map template persistence for the editor save/load UI. Map names are references
    /// (<see cref="StationMapFile.Reference"/>): <c>user:Firststation</c> is the user's copy of Firststation.
    /// </summary>
    public interface IMapEditorPersistence
    {
        IReadOnlyList<MapEditorMapEntry> ListMaps();
        /// <param name="savedAs">The map written: in a player build, saving an official map writes the user's copy of it.</param>
        bool Save(string mapName, bool overwrite, out string savedAs);
        bool Load(string mapName);
        /// <summary>Deletes a user map; false for an official map, which the game never deletes.</summary>
        bool Delete(string mapName);
        bool Rename(string oldName, string newName);
        bool Exists(string mapName);
    }

    /// <summary>
    /// v1 persistence via TileSubSystem and <see cref="StationMaps"/>, which finds official and user maps and says where a
    /// save goes.
    /// </summary>
    public sealed class MapEditorLocalPersistence : IMapEditorPersistence
    {
        private readonly TileSubSystem _tileSystem;
        private const string QuicksavePrefix = "quicksave_";

        /// <summary>
        /// Former bug wrote templates under StationTemplates/StationTemplates/ because the
        /// editor prepended SavePath and PersistenceSubSystem prepended it again.
        /// </summary>
        private static string DoubledStationTemplatesPath =>
            PersistencePaths.StationTemplates + PersistencePaths.StationTemplates;

        public MapEditorLocalPersistence(TileSubSystem tileSystem) => _tileSystem = tileSystem;

        public IReadOnlyList<MapEditorMapEntry> ListMaps()
        {
            MigrateDoubledSavePathIfNeeded();
            MapFileSharing.ImportDroppedArchives();

            // Official stations, then dev maps, as the official list orders them; then user maps, quicksaves first
            // and newest-named first.
            IReadOnlyList<MapListing> listings = StationMaps.Current().Listings();
            IEnumerable<MapListing> userMaps = listings
                .Where(listing => listing.Class == MapClass.User)
                .OrderByDescending(listing => IsQuicksave(listing.Name))
                .ThenByDescending(listing => listing.Name, StringComparer.OrdinalIgnoreCase);
            return listings
                .Where(listing => listing.Class != MapClass.User)
                .Concat(userMaps)
                .Select(listing => new MapEditorMapEntry
                {
                    Name = listing.Name,
                    DisplayLabel = listing.Label,
                    IsQuicksave = IsQuicksave(listing.Name),
                    Class = listing.Class,
                })
                .ToList();
        }

        public bool Save(string mapName, bool overwrite, out string savedAs)
        {
            savedAs = null;
            return SubSystems.TryGet(out PersistenceSubSystem persistence)
                && persistence.SaveStationTemplate(mapName, overwrite, out savedAs);
        }

        public bool Load(string mapName)
        {
            MigrateDoubledSavePathIfNeeded();
            _tileSystem.Load(mapName);
            return true;
        }

        public bool Delete(string mapName)
        {
            if (LocalStorage.FolderAlreadyContainsName(DoubledStationTemplatesPath, mapName))
                LocalStorage.DeleteFile(DoubledStationTemplatesPath + "/" + mapName);

            return StationMaps.Current().TryDelete(mapName);
        }

        public bool Rename(string oldName, string newName)
        {
            MigrateDoubledSavePathIfNeeded();
            return StationMaps.Current().TryRename(oldName, newName);
        }

        public bool Exists(string mapName) => _tileSystem.MapNameAlreadyExist(mapName);

        private static bool IsQuicksave(string mapName) =>
            StationMaps.NameOf(mapName).StartsWith(QuicksavePrefix, StringComparison.Ordinal);

        /// <summary>
        /// Moves files from the doubled StationTemplates/StationTemplates folder into the user maps folder
        /// when the name is free there, so previously "invisible" saves show up in the list.
        /// </summary>
        private static void MigrateDoubledSavePathIfNeeded()
        {
            List<string> nestedFiles = LocalStorage.GetAllObjectsNameInFolder(DoubledStationTemplatesPath);
            if (nestedFiles.Count == 0)
                return;

            foreach (string file in nestedFiles)
            {
                int dot = file.LastIndexOf('.');
                string name = dot > 0 ? file[..dot] : file;
                if (LocalStorage.FolderAlreadyContainsName(PersistencePaths.UserMaps, name))
                    continue;

                System.IO.Directory.CreateDirectory(MapFileSharing.UserMapsFolder);
                LocalStorage.RenameFile(
                    DoubledStationTemplatesPath + "/" + name,
                    PersistencePaths.UserMaps + "/" + name);
            }
        }
    }
}
