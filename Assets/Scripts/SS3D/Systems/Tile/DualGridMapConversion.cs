using SS3D.Data.Persistence;
using SS3D.Systems.Persistence;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Copies a station template onto the dual-grid walls (owner, 2026-12-03: "a copy of the map on the new system"), or
    /// converts an old map as it loads (<see cref="ForLoading"/>; owner, 2026-12-24):
    /// every classic wall (<see cref="ExperimentalWallRules.ClassicWalls"/>) becomes a dual-grid one, and the copy is
    /// tagged <see cref="ExperimentalWallRules.MapTag"/>. Windows turn to glass and the rest to steel, each reinforced one
    /// to its reinforced kind (owner, 2026-12-03, once the kit had reinforced walls). The rest of the map is copied as it
    /// is, wall panels included (the plain dual-grid walls keep <c>WallPanels</c> and its setup; the reinforced ones have
    /// none, like their classic prefabs). Works on the saved template, so no round needs to run.
    /// </summary>
    public static class DualGridMapConversion
    {
        public const string SteelWall = "DualGridSteelWall";

        public const string GlassWall = "DualGridSteelWindow";

        public const string ReinforcedSteelWall = "DualGridSteelWallReinforced";

        public const string ReinforcedGlassWall = "DualGridSteelWindowReinforced";

        /// <summary>Added to the source template's name to name the copy.</summary>
        public const string CopySuffix = "-dualgrid";

        /// <summary>The dual-grid walls the conversion places, for looking up their prefab ids.</summary>
        public static readonly IReadOnlyList<string> Replacements = new[] { SteelWall, GlassWall, ReinforcedSteelWall, ReinforcedGlassWall };

        /// <summary>
        /// The dual-grid wall <paramref name="classicWall"/> becomes: glass for a window, else steel, reinforced when it
        /// is.
        /// </summary>
        public static string Replacement(string classicWall)
        {
            bool window = classicWall != null && classicWall.Contains("Window", StringComparison.Ordinal);
            if (classicWall != null && classicWall.Contains("Reinforced", StringComparison.Ordinal))
                return window ? ReinforcedGlassWall : ReinforcedSteelWall;

            return window ? GlassWall : SteelWall;
        }

        /// <summary>
        /// A converted copy of <paramref name="source"/>, named <paramref name="copyName"/>; <paramref name="source"/> is
        /// left as it was. <paramref name="ids"/> holds the replacements' prefab ids (<c>ObjectAssetReference.Id</c>) by
        /// name; a replacement without one is saved by name alone, which still loads. <paramref name="converted"/> counts
        /// the walls changed, by their classic name.
        /// </summary>
        public static PersistenceEnvelope Convert(PersistenceEnvelope source, string copyName, IReadOnlyDictionary<string, string> ids,
            out Dictionary<string, int> converted)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));

            PersistenceEnvelope copy = JsonUtility.FromJson<PersistenceEnvelope>(JsonUtility.ToJson(source));
            copy.createdAt = DateTime.UtcNow.ToString("o");
            int tilemapIndex = copy.chunks.FindIndex(chunk => chunk.contributorId == TileMapPersistenceContributor.ContributorIdValue);
            if (tilemapIndex < 0)
                throw new InvalidOperationException("The template has no tile map.");

            converted = new Dictionary<string, int>(StringComparer.Ordinal);
            PersistenceChunk tilemap = copy.chunks[tilemapIndex];
            SavedTileMap map = JsonUtility.FromJson<SavedTileMap>(tilemap.payloadJson);
            map.mapName = copyName;
            foreach (SavedTileChunk chunk in map.savedChunkList ?? Array.Empty<SavedTileChunk>())
            {
                foreach (ISavedTileLocation location in chunk.savedTiles ?? Array.Empty<ISavedTileLocation>())
                {
                    switch (location)
                    {
                        case SavedTileSingleLocation single:
                            single._placedSaveObject = ConvertRecord(single._placedSaveObject, ids, converted);
                            break;
                        case SavedTileCardinalLocation { _placedSaveObjects: not null } cardinal:
                            for (int i = 0; i < cardinal._placedSaveObjects.Count; i++)
                                cardinal._placedSaveObjects[i] = ConvertRecord(cardinal._placedSaveObjects[i], ids, converted);
                            break;
                    }
                }
            }

            tilemap.payloadJson = JsonUtility.ToJson(map);
            Tag(copy, tilemapIndex);
            return copy;
        }

        /// <summary>
        /// <paramref name="template"/> on the dual-grid walls: itself when it is tagged for them already or has no tile
        /// map, else a converted copy, whose file changes only when the map is next saved. The walls carry no prefab id,
        /// so they load by name.
        /// </summary>
        public static PersistenceEnvelope ForLoading(PersistenceEnvelope template, string mapName)
        {
            if (template?.chunks == null || IsTagged(template)
                || !template.chunks.Exists(chunk => chunk.contributorId == TileMapPersistenceContributor.ContributorIdValue))
                return template;

            return Convert(template, mapName, null, out _);
        }

        private static bool IsTagged(PersistenceEnvelope template)
        {
            PersistenceChunk info = template.chunks.Find(chunk => chunk.contributorId == MapInfoPersistenceContributor.ContributorIdValue);
            return !string.IsNullOrEmpty(info?.payloadJson)
                && JsonUtility.FromJson<SavedMapInfoPayload>(info.payloadJson).tags?.Contains(ExperimentalWallRules.MapTag) == true;
        }

        private static SavedPlacedTileObject ConvertRecord(SavedPlacedTileObject record, IReadOnlyDictionary<string, string> ids,
            Dictionary<string, int> converted)
        {
            if (!ExperimentalWallRules.IsClassicWall(record.tileObjectSOName))
                return record;

            converted.TryGetValue(record.tileObjectSOName, out int count);
            converted[record.tileObjectSOName] = count + 1;
            string replacement = Replacement(record.tileObjectSOName);
            record.tileObjectSOName = replacement;
            record.id = ids != null && ids.TryGetValue(replacement, out string id) && id != null ? id : string.Empty;

            // A dual-grid wall faces North or East: standing alone, it runs north–south or east–west along it.
            record.dir = record.dir is Direction.East or Direction.West ? Direction.East : Direction.North;
            record.yaw = 0f;
            return record;
        }

        /// <summary>Adds the tag to the template's map-info chunk, keeping any other tags, or adds the chunk after the tile map.</summary>
        private static void Tag(PersistenceEnvelope copy, int tilemapIndex)
        {
            PersistenceChunk info = copy.chunks.Find(chunk => chunk.contributorId == MapInfoPersistenceContributor.ContributorIdValue);
            SavedMapInfoPayload payload = info != null && !string.IsNullOrEmpty(info.payloadJson)
                ? JsonUtility.FromJson<SavedMapInfoPayload>(info.payloadJson)
                : new SavedMapInfoPayload();
            payload.tags = (payload.tags ?? Array.Empty<string>()).Append(ExperimentalWallRules.MapTag).Distinct().ToArray();
            if (info == null)
            {
                info = new PersistenceChunk { contributorId = MapInfoPersistenceContributor.ContributorIdValue };
                copy.chunks.Insert(tilemapIndex + 1, info);
            }

            info.payloadJson = JsonUtility.ToJson(payload);
        }
    }
}
