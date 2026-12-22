using System;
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

        /// <summary>The lineage of the map file at <paramref name="fullPath"/>, or null. <see cref="MapFileCache"/> keeps it.</summary>
        public static MapLineage ReadFile(string fullPath)
        {
            if (!File.Exists(fullPath)) return null;
            try
            {
                return From(JsonUtility.FromJson<PersistenceEnvelope>(File.ReadAllText(fullPath)));
            }
            catch (Exception exception) when (exception is ArgumentException or IOException)
            {
                return null;
            }
        }

        /// <summary>The sha256 of a file's bytes as lowercase hex, the hash the release manifests record, or null.</summary>
        public static string Sha256OfFile(string fullPath)
        {
            if (!File.Exists(fullPath)) return null;
            using SHA256 sha256 = SHA256.Create();
            using FileStream stream = File.OpenRead(fullPath);
            return string.Concat(sha256.ComputeHash(stream).Select(b => b.ToString("x2")));
        }
    }
}
