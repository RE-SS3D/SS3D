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
    /// The saved tile groups (the editor's templates): one JSON file each on the machine that runs the server, as its maps
    /// are. No map refers to them and they refer to none. The server's own are in <see cref="PersistencePaths.TileGroups"/>;
    /// the official ones, which ship with the game, in <see cref="PersistencePaths.OfficialTemplates"/>, and change only in
    /// the Unity Editor. A name is one template: an official one hides a server's own that is called the same.
    /// </summary>
    public static class TileGroupStore
    {
        public const int MaxNameLength = 32;

        /// <summary>The official templates of the shuttles that dock at the station's markers.</summary>
        public const string EvacuationShuttle = "Evacuation";
        public const string CargoShuttle = "Cargo";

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

        /// <summary>Whether this server may change what ships with the game: only from the Unity Editor.</summary>
        public static bool CanEditOfficial => UnityEngine.Application.isEditor;

        /// <summary>Writes the group under its name, over one already called that (an official one stays official).</summary>
        public static bool Save(TileGroup group, out string refusal)
        {
            string name = CleanName(group?.name);
            refusal = "Give the template a name first.";
            if (name == null || IsLocked(name, out refusal))
                return false;

            refusal = "The template could not be written to disk.";
            // Typed in another case it is still the same template: files on Windows don't tell the two apart.
            name = StoredName(PersistencePaths.OfficialTemplates, name) ?? StoredName(PersistencePaths.TileGroups, name) ?? name;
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
                group.official = IsOfficial(clean);
                return group;
            }
            catch (ArgumentException exception)
            {
                Log.Warning(typeof(TileGroupStore), "Template {name} can't be read: {error}", Logs.ServerOnly, clean, exception.Message);
                return null;
            }
        }

        public static bool IsOfficial(string name) => StoredName(PersistencePaths.OfficialTemplates, name) != null;

        public static bool Exists(string name) => IsOfficial(name) || StoredName(PersistencePaths.TileGroups, name) != null;

        /// <summary>Gives a template another name, in the folder it is in.</summary>
        public static bool Rename(string from, string to, out string refusal)
        {
            string old = CleanName(from);
            string name = CleanName(to);
            if (!CanChange(old, out refusal))
                return false;

            if (name == null || (Exists(name) && !string.Equals(old, name, StringComparison.OrdinalIgnoreCase)))
            {
                refusal = name == null ? "Give the template a name first." : $"There is already a template called \"{name}\".";
                return false;
            }

            if (old != name)
                LocalStorage.RenameFile(PathOf(old), FolderOf(old) + "/" + name);
            return true;
        }

        /// <summary>Makes a template official (it ships with the game once committed), or the server's own again.</summary>
        public static bool SetOfficial(string name, bool official, out string refusal)
        {
            string clean = CleanName(name);
            if (!CanChange(clean, out refusal))
                return false;

            refusal = "Official templates change only in the Unity Editor.";
            if (!CanEditOfficial)
                return false;

            if (IsOfficial(clean) == official)
                return true;

            // While it was official it hid the server's own of the same name; don't write over that one now.
            if (!official && StoredName(PersistencePaths.TileGroups, clean) != null)
            {
                refusal = $"This server also has its own template called \"{clean}\". Rename this one first.";
                return false;
            }

            // Written and only then removed, so nothing is lost when the other folder can't be written to; saving makes the folder.
            TileGroup group = Load(clean);
            string old = PathOf(clean);
            string target = (official ? PersistencePaths.OfficialTemplates : PersistencePaths.TileGroups) + "/" + clean;
            refusal = "The template could not be written to disk.";
            if (group == null || !LocalStorage.SaveObject(target, group, overwrite: true))
                return false;

            LocalStorage.DeleteFile(old);
            return true;
        }

        public static bool Delete(string name, out string refusal)
        {
            string clean = CleanName(name);
            if (!CanChange(clean, out refusal))
                return false;

            LocalStorage.DeleteFile(PathOf(clean));
            return true;
        }

        /// <summary>Every group, by name. A file that can't be read, or whose name can't be asked for, is left out.</summary>
        public static List<TileGroup> LoadAll()
        {
            List<TileGroup> groups = new();
            HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
            foreach (string folder in new[] { PersistencePaths.OfficialTemplates, PersistencePaths.TileGroups })
            {
                foreach (string file in LocalStorage.GetAllObjectsNameInFolder(folder))
                {
                    string name = System.IO.Path.GetFileNameWithoutExtension(file);
                    if (CleanName(name) == name && seen.Add(name) && Load(name) is { } group)
                        groups.Add(group);
                }
            }

            groups.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));
            return groups;
        }

        /// <summary>The spelling of <paramref name="name"/> in <paramref name="folder"/>; null when it isn't there.</summary>
        private static string StoredName(string folder, string name)
        {
            foreach (string file in LocalStorage.GetAllObjectsNameInFolder(folder))
            {
                string stored = System.IO.Path.GetFileNameWithoutExtension(file);
                if (string.Equals(stored, name, StringComparison.OrdinalIgnoreCase))
                    return stored;
            }

            return null;
        }

        private static bool CanChange(string name, out string refusal)
        {
            refusal = "That template is already gone.";
            return name != null && Exists(name) && !IsLocked(name, out refusal);
        }

        private static bool IsLocked(string name, out string refusal)
        {
            refusal = "That template ships with the game and can't be changed here.";
            return !CanEditOfficial && IsOfficial(name);
        }

        private static string FolderOf(string name) => IsOfficial(name) ? PersistencePaths.OfficialTemplates : PersistencePaths.TileGroups;

        private static string PathOf(string name) => FolderOf(name) + "/" + name;
    }
}
