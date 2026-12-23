using SS3D.Data.Management;
using SS3D.Data.Persistence;
using SS3D.Logging;
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.TileGroups
{
    /// <summary>
    /// The saved tile groups: one JSON file each in <see cref="PersistencePaths.TileGroups"/>, on the machine that runs the
    /// server, as its maps are. No map refers to them and they refer to none.
    /// </summary>
    public static class TileGroupStore
    {
        public const int MaxNameLength = 32;

        /// <summary>
        /// <paramref name="name"/> as a file may be called: letters, digits, spaces, dashes and underscores. Null when
        /// nothing is left. Every name goes through here, so one a client sent can't point outside the folder.
        /// </summary>
        public static string CleanName(string name)
        {
            if (string.IsNullOrEmpty(name))
                return null;

            StringBuilder clean = new();
            foreach (char character in name.Trim())
            {
                if (clean.Length < MaxNameLength && (char.IsLetterOrDigit(character) || character is ' ' or '-' or '_'))
                    clean.Append(character);
            }

            string result = clean.ToString().Trim();
            return result.Length == 0 ? null : result;
        }

        /// <summary>Writes the group under its name, over one already called that.</summary>
        public static bool Save(TileGroup group)
        {
            string name = CleanName(group?.name);
            if (name == null)
                return false;

            group.name = name;
            return LocalStorage.SaveObject(PathOf(name), group, overwrite: true);
        }

        /// <summary>The group called <paramref name="name"/>; null when there is none, or its file can't be read.</summary>
        public static TileGroup Load(string name)
        {
            string clean = CleanName(name);
            if (clean == null || !LocalStorage.TryReadRaw(PathOf(clean), out string json))
                return null;

            try
            {
                TileGroup group = JsonUtility.FromJson<TileGroup>(json);
                if (group?.cells == null || group.cells.Length == 0)
                    return null;

                // The file's name is the group's, so a renamed or copied file works.
                group.name = clean;
                return group;
            }
            catch (ArgumentException exception)
            {
                Log.Warning(typeof(TileGroupStore), "Tile group {name} can't be read: {error}", Logs.ServerOnly, clean, exception.Message);
                return null;
            }
        }

        public static bool Delete(string name)
        {
            string clean = CleanName(name);
            if (clean == null || !LocalStorage.FolderAlreadyContainsName(PersistencePaths.TileGroups, clean))
                return false;

            LocalStorage.DeleteFile(PathOf(clean));
            return true;
        }

        /// <summary>Every group, by name. A file that can't be read, or whose name can't be asked for, is left out.</summary>
        public static List<TileGroup> LoadAll()
        {
            List<TileGroup> groups = new();
            foreach (string file in LocalStorage.GetAllObjectsNameInFolder(PersistencePaths.TileGroups))
            {
                string name = System.IO.Path.GetFileNameWithoutExtension(file);
                if (CleanName(name) == name && Load(name) is { } group)
                    groups.Add(group);
            }

            groups.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));
            return groups;
        }

        private static string PathOf(string name) => PersistencePaths.TileGroups + "/" + name;
    }
}
