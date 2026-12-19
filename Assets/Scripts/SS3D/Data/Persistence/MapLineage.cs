using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEngine;

namespace SS3D.Data.Persistence
{
    /// <summary>
    /// What a user map was based on: the official map it was copied from and that file's sha256 (2026-12_map-lifecycle.md,
    /// Lineage chunk). The <c>lineage</c> chunk is written into user maps only, never into an official file.
    /// </summary>
    [Serializable]
    public sealed class MapLineage
    {
        public const string ContributorId = "lineage";

        /// <summary>The manifest <c>id</c> of the official map.</summary>
        public string baseId;
        /// <summary>The sha256 of the official file as it was loaded, lowercase hex.</summary>
        public string baseSha256;
        /// <summary>The build that loaded it.</summary>
        public string baseGameVersion;

        public static MapLineage Of(string baseId, string baseSha256, string gameVersion) =>
            new() { baseId = baseId, baseSha256 = baseSha256, baseGameVersion = gameVersion };

        /// <summary>The lineage chunk of <paramref name="envelope"/>, or null when it has none.</summary>
        public static MapLineage From(PersistenceEnvelope envelope)
        {
            PersistenceChunk chunk = envelope?.chunks?.FirstOrDefault(candidate => candidate?.contributorId == ContributorId);
            if (string.IsNullOrEmpty(chunk?.payloadJson)) return null;
            try
            {
                MapLineage lineage = JsonUtility.FromJson<MapLineage>(chunk.payloadJson);
                return string.IsNullOrEmpty(lineage?.baseId) ? null : lineage;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        public PersistenceChunk ToChunk() => new() { contributorId = ContributorId, payloadJson = JsonUtility.ToJson(this) };

        private static readonly Dictionary<string, (DateTime written, long length, MapLineage lineage)> FileLineages = new();
        private static readonly Dictionary<string, (DateTime written, long length, string sha)> FileHashes = new();

        /// <summary>The lineage of the map file at <paramref name="fullPath"/>, or null. Cached until the file changes.</summary>
        public static MapLineage ReadFile(string fullPath)
        {
            var info = new FileInfo(fullPath);
            if (!info.Exists) return null;
            if (FileLineages.TryGetValue(fullPath, out var cached) && cached.written == info.LastWriteTimeUtc && cached.length == info.Length)
                return cached.lineage;

            MapLineage lineage;
            try
            {
                lineage = From(JsonUtility.FromJson<PersistenceEnvelope>(File.ReadAllText(fullPath)));
            }
            catch (Exception exception) when (exception is ArgumentException or IOException)
            {
                lineage = null;
            }

            FileLineages[fullPath] = (info.LastWriteTimeUtc, info.Length, lineage);
            return lineage;
        }

        /// <summary>The sha256 of a file's bytes as lowercase hex, the hash the release manifests record. Cached until it changes.</summary>
        public static string Sha256OfFile(string fullPath)
        {
            var info = new FileInfo(fullPath);
            if (!info.Exists) return null;
            if (FileHashes.TryGetValue(fullPath, out var cached) && cached.written == info.LastWriteTimeUtc && cached.length == info.Length)
                return cached.sha;

            using SHA256 sha256 = SHA256.Create();
            using FileStream stream = File.OpenRead(fullPath);
            string hash = string.Concat(sha256.ComputeHash(stream).Select(b => b.ToString("x2")));
            FileHashes[fullPath] = (info.LastWriteTimeUtc, info.Length, hash);
            return hash;
        }
    }
}
