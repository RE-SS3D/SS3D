using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace SS3D.Permissions
{
    /// <summary>
    /// The ban file: one ban a line, so one bad line loses one ban. A save writes the whole file beside it and swaps it in, so
    /// a crash leaves the old list or the new one, then refreshes the backup. A file that can't be read is kept aside.
    /// </summary>
    public sealed class BanStore
    {
        private const string Header = "# SS3D bans, one per line. Edit only while the server is stopped. Next ban: ";

        private readonly string _path;
        private bool _isDamaged;

        public BanStore(string path) => _path = path;

        private string Backup => _path + ".bak";

        /// <summary>The bans on file, those that have ended included.</summary>
        /// <param name="nextId">The number the next ban gets.</param>
        /// <param name="problem">What an admin should know, or null when the file was fine or there is none yet.</param>
        public List<Ban> Load(out int nextId, out string problem)
        {
            problem = null;
            List<Ban> bans = Read(_path, out nextId, out int badLines, out bool isReadable);
            bool exists = File.Exists(_path);
            _isDamaged = exists && (!isReadable || badLines > 0);
            if (isReadable)
            {
                problem = badLines > 0 ? $"{badLines} line(s) of the ban list can't be read, so those bans don't count." : null;
                return bans;
            }

            if (!exists && !File.Exists(Backup))
            {
                return bans;
            }

            string what = exists ? "The ban list can't be read" : "The ban list is gone";
            bans = Read(Backup, out nextId, out _, out isReadable);
            problem = isReadable
                ? $"{what}; its backup is in use, with {bans.Count} ban(s)."
                : $"{what}, nor can its backup: nobody is banned until you ban them again.";
            return bans;
        }

        /// <summary>False when the disk refused it: the file is as it was, and <paramref name="error"/> says why.</summary>
        public bool Save(IEnumerable<Ban> bans, int nextId, out string error)
        {
            StringBuilder text = new();
            text.Append(Header).Append(nextId.ToString(CultureInfo.InvariantCulture)).Append('\n');
            foreach (Ban ban in bans)
            {
                text.Append(JsonUtility.ToJson(ban)).Append('\n');
            }

            string temporary = _path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                if (_isDamaged)
                {
                    string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
                    File.Copy(_path, Path.ChangeExtension(_path, $"broken-{stamp}{Path.GetExtension(_path)}"), true);
                    _isDamaged = false;
                }

                using (FileStream file = new(temporary, FileMode.Create, FileAccess.Write))
                {
                    byte[] bytes = Encoding.UTF8.GetBytes(text.ToString());
                    file.Write(bytes, 0, bytes.Length);
                    file.Flush(true);
                }

                if (File.Exists(_path))
                {
                    File.Replace(temporary, _path, null);
                }
                else
                {
                    File.Move(temporary, _path);
                }

                error = null;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                error = exception.GetType().Name;
                return false;
            }

            RefreshBackup();
            return true;
        }

        /// <summary>
        /// After the swap, and of the new list: an ended ban's address must not live on in the backup. The bans are saved by now, so
        /// a failure here is the log's business and not the admin's.
        /// </summary>
        private void RefreshBackup()
        {
            try
            {
                File.Copy(_path, Backup, true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning($"[Bans] The ban list is saved, but its backup isn't: {exception.GetType().Name}");
            }
        }

        /// <param name="isReadable">A ban could be read, or it is a list with none: an empty file is a damaged one.</param>
        private static List<Ban> Read(string path, out int nextId, out int badLines, out bool isReadable)
        {
            List<Ban> bans = new();
            nextId = 1;
            badLines = 0;
            isReadable = false;
            bool hasHeader = false;
            string[] lines;
            try
            {
                lines = File.Exists(path) ? File.ReadAllLines(path) : Array.Empty<string>();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return bans;
            }

            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0)
                {
                    continue;
                }

                if (line.StartsWith(Header.Trim(), StringComparison.Ordinal))
                {
                    hasHeader = true;
                    if (int.TryParse(line.Substring(Header.Trim().Length), out int next))
                    {
                        nextId = Math.Max(nextId, next);
                    }
                }
                else if (TryRead(line, out Ban ban))
                {
                    nextId = Math.Max(nextId, ban.id + 1);
                    bans.Add(ban);
                }
                else
                {
                    badLines++;
                }
            }

            // Lines written by hand may leave the number out.
            foreach (Ban ban in bans)
            {
                if (ban.id == 0)
                {
                    ban.id = nextId++;
                }
            }

            isReadable = bans.Count > 0 || (hasHeader && badLines == 0);
            return bans;
        }

        /// <summary>A line that names nobody is a bad one: it must not match everybody.</summary>
        private static bool TryRead(string line, out Ban ban)
        {
            ban = null;
            if (line[0] != '{')
            {
                return false;
            }

            try
            {
                ban = JsonUtility.FromJson<Ban>(line);
            }
            catch (ArgumentException)
            {
                return false;
            }

            if (ban == null || ban.expiresAt < 0 || ban.id < 0 || ban.id == int.MaxValue)
            {
                return false;
            }

            ban.address = BanRules.AddressKey(ban.address) ?? string.Empty;
            return ban.HasAddress || BanRules.NameKey(ban.ckey).Length > 0;
        }
    }
}
