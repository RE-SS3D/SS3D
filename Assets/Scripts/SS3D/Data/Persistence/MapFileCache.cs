using System;
using System.Collections.Generic;
using System.IO;

namespace SS3D.Data.Persistence
{
    /// <summary>
    /// What was read of each map file, its <see cref="MapLineage"/> and sha256, until the file changes (its write time or
    /// length). An instance its owner keeps: the persistence subsystem for the session, a <see cref="StationMaps"/> for its
    /// own life.
    /// </summary>
    public sealed class MapFileCache
    {
        private readonly Dictionary<string, (DateTime written, long length, MapLineage lineage)> _lineages = new();
        private readonly Dictionary<string, (DateTime written, long length, string sha)> _hashes = new();

        /// <summary>The lineage of the map file at <paramref name="fullPath"/>, or null.</summary>
        public MapLineage Lineage(string fullPath)
        {
            var info = new FileInfo(fullPath);
            if (!info.Exists)
            {
                return null;
            }

            if (_lineages.TryGetValue(fullPath, out var cached) && cached.written == info.LastWriteTimeUtc && cached.length == info.Length)
            {
                return cached.lineage;
            }

            MapLineage lineage = MapLineage.ReadFile(fullPath);
            _lineages[fullPath] = (info.LastWriteTimeUtc, info.Length, lineage);
            return lineage;
        }

        /// <summary>The sha256 of the file at <paramref name="fullPath"/> as lowercase hex, or null.</summary>
        public string Sha256(string fullPath)
        {
            var info = new FileInfo(fullPath);
            if (!info.Exists)
            {
                return null;
            }

            if (_hashes.TryGetValue(fullPath, out var cached) && cached.written == info.LastWriteTimeUtc && cached.length == info.Length)
            {
                return cached.sha;
            }

            string sha = MapLineage.Sha256OfFile(fullPath);
            _hashes[fullPath] = (info.LastWriteTimeUtc, info.Length, sha);
            return sha;
        }
    }
}
