#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using SS3D.Systems.Tile.SpawnPoints;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>
    /// Stable catalog keys for spawn-point library entries (<c>spawn:job:…</c> / <c>spawn:antag:…</c> /
    /// <c>spawn:creature:…</c>), the patrol and delivery beacons' (<see cref="BeaconKey"/>, <see cref="DeliveryKey"/>) and the docks' (<see cref="DockKey"/>, <see cref="CargoDockKey"/>).
    /// </summary>
    public static class MapEditorSpawnCatalog
    {
        public const string JobPrefix = "spawn:job:";
        public const string AntagPrefix = "spawn:antag:";
        public const string CreaturePrefix = "spawn:creature:";
        /// <summary>The one patrol beacon entry: a beacon's name and next stop are given when it is placed.</summary>
        public const string BeaconKey = "spawn:beacon";
        public const string BeaconLabel = "Patrol Beacon";
        /// <summary>A place MULEbots deliver to, facing where the load is put down. It is named when it is placed.</summary>
        public const string DeliveryKey = "spawn:delivery";
        public const string DeliveryLabel = "Delivery Beacon";
        /// <summary>The airlock the emergency shuttle docks at, facing out of the station.</summary>
        public const string DockKey = "spawn:evacdock";
        public const string DockLabel = "Evac Dock";

        /// <summary>The airlock the cargo shuttle docks at, facing out of the station.</summary>
        public const string CargoDockKey = "spawn:cargodock";
        public const string CargoDockLabel = "Cargo Dock";

        private static Func<IReadOnlyList<(string Id, string Name)>> CreatureSource;

        private static Func<string, VectorImage> CreatureIconSource;

        /// <summary>
        /// Creatures offered for authoring, as NPC catalog ids with their palette names. Tile can't see the NPC catalog,
        /// which depends on it, so Npc hands it over with <see cref="SetCreatureSource"/>; a new creature needs no edit here.
        /// Empty until then.
        /// </summary>
        public static IReadOnlyList<(string Id, string Name)> Creatures =>
            CreatureSource?.Invoke() ?? Array.Empty<(string Id, string Name)>();

        /// <summary>Npc, on load in players and the editor: where <see cref="Creatures"/> comes from. Read on each use.</summary>
        public static void SetCreatureSource(Func<IReadOnlyList<(string Id, string Name)>> source) => CreatureSource = source;

        /// <summary>A creature's own library glyph, from its NPC catalog entry; null when it has none.</summary>
        public static VectorImage CreatureIcon(string creatureId) =>
            string.IsNullOrEmpty(creatureId) ? null : CreatureIconSource?.Invoke(creatureId);

        /// <summary>Npc, beside <see cref="SetCreatureSource"/>: where <see cref="CreatureIcon"/> comes from.</summary>
        public static void SetCreatureIconSource(Func<string, VectorImage> source) => CreatureIconSource = source;

        /// <summary>
        /// Job tags available for authoring. Mirrors current <c>RoleData</c> names
        /// (Captain / Assistant / Security / Engineer / Doctor / Chemist / Bartender / Botanist / Janitor / Cargo Technician /
        /// Quartermaster); extend when new roles ship.
        /// </summary>
        public static readonly string[] DefaultJobNames = { "Captain", "Assistant", "Security", "Engineer", "Doctor", "Chemist", "Bartender", "Botanist", "Janitor",
            "Cargo Technician", "Quartermaster" };

        public static string EncodeJob(string jobName) => $"{JobPrefix}{jobName}";

        public static string EncodeAntagonist(AntagonistSpawnCategory category) =>
            $"{AntagPrefix}{category}";

        public static string EncodeCreature(string creatureId) => $"{CreaturePrefix}{creatureId}";

        public static string Encode(SpawnPointRecord record) =>
            record.Kind switch
            {
                SpawnPointKind.Job => EncodeJob(record.JobName),
                SpawnPointKind.Creature => EncodeCreature(record.CreatureId),
                SpawnPointKind.PatrolBeacon => BeaconKey,
                SpawnPointKind.DeliveryBeacon => DeliveryKey,
                SpawnPointKind.EvacDock => DockKey,
                SpawnPointKind.CargoDock => CargoDockKey,
                _ => EncodeAntagonist(record.AntagonistCategory),
            };

        public static bool TryDecodeCreature(string assetName, out string creatureId)
        {
            creatureId = null;
            if (string.IsNullOrEmpty(assetName) || !assetName.StartsWith(CreaturePrefix, StringComparison.OrdinalIgnoreCase))
                return false;

            string id = assetName.Substring(CreaturePrefix.Length);
            foreach ((string Id, string Name) creature in Creatures)
            {
                if (string.Equals(creature.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    creatureId = creature.Id;
                    return true;
                }
            }

            return false;
        }

        public static string FormatCreature(string creatureId)
        {
            foreach ((string Id, string Name) creature in Creatures)
            {
                if (creature.Id == creatureId)
                {
                    return creature.Name;
                }
            }

            return creatureId;
        }

        public static bool TryDecode(string assetName, out SpawnPointKind kind, out string jobName,
            out AntagonistSpawnCategory category)
        {
            kind = default;
            jobName = null;
            category = default;

            if (string.IsNullOrEmpty(assetName))
                return false;

            if (string.Equals(assetName, BeaconKey, StringComparison.OrdinalIgnoreCase))
            {
                kind = SpawnPointKind.PatrolBeacon;
                return true;
            }

            if (string.Equals(assetName, DeliveryKey, StringComparison.OrdinalIgnoreCase))
            {
                kind = SpawnPointKind.DeliveryBeacon;
                return true;
            }

            if (string.Equals(assetName, DockKey, StringComparison.OrdinalIgnoreCase))
            {
                kind = SpawnPointKind.EvacDock;
                return true;
            }

            if (string.Equals(assetName, CargoDockKey, StringComparison.OrdinalIgnoreCase))
            {
                kind = SpawnPointKind.CargoDock;
                return true;
            }

            if (assetName.StartsWith(JobPrefix, StringComparison.OrdinalIgnoreCase))
            {
                jobName = assetName.Substring(JobPrefix.Length);
                if (string.IsNullOrWhiteSpace(jobName))
                    return false;

                kind = SpawnPointKind.Job;
                return true;
            }

            if (assetName.StartsWith(AntagPrefix, StringComparison.OrdinalIgnoreCase))
            {
                string token = assetName.Substring(AntagPrefix.Length);
                if (!Enum.TryParse(token, ignoreCase: true, out category))
                    return false;

                kind = SpawnPointKind.Antagonist;
                return true;
            }

            if (TryDecodeCreature(assetName, out _))
            {
                kind = SpawnPointKind.Creature;
                return true;
            }

            return false;
        }

        public static bool IsSpawnKey(string assetName) =>
            TryDecode(assetName, out _, out _, out _);

        public static string DisplayName(string assetName)
        {
            if (TryDecodeCreature(assetName, out string creatureId))
                return FormatCreature(creatureId);

            if (!TryDecode(assetName, out SpawnPointKind kind, out string jobName,
                    out AntagonistSpawnCategory category))
                return assetName;

            return kind switch
            {
                SpawnPointKind.Job => $"Job: {jobName}",
                SpawnPointKind.PatrolBeacon => BeaconLabel,
                SpawnPointKind.DeliveryBeacon => DeliveryLabel,
                SpawnPointKind.EvacDock => DockLabel,
                SpawnPointKind.CargoDock => CargoDockLabel,
                _ => $"Antag: {FormatAntagonist(category)}",
            };
        }

        /// <summary>
        /// Antagonists that enter the round at a marker, and so get a palette entry. Traitor and Malfunctioning AI are
        /// assigned to a crew member or the AI already aboard, so a marker for them would do nothing.
        /// </summary>
        public static readonly AntagonistSpawnCategory[] MarkerAntagonists = { AntagonistSpawnCategory.NuclearOperatives };

        public static string FormatAntagonist(AntagonistSpawnCategory category) =>
            category switch
            {
                AntagonistSpawnCategory.Traitor => "Traitor",
                AntagonistSpawnCategory.MalfunctioningAI => "Malfunctioning AI",
                AntagonistSpawnCategory.NuclearOperatives => "Nuclear Operatives",
                _ => category.ToString(),
            };

        public static SpawnPointRecord ToRecord(string assetName, Vector3 position, Direction direction)
        {
            if (TryDecodeCreature(assetName, out string creatureId))
                return SpawnPointRecord.ForCreature(creatureId, position, direction);

            if (!TryDecode(assetName, out SpawnPointKind kind, out string jobName,
                    out AntagonistSpawnCategory category))
                return default;

            return kind switch
            {
                SpawnPointKind.Job => SpawnPointRecord.ForJob(jobName, position, direction),
                SpawnPointKind.PatrolBeacon => SpawnPointRecord.ForPatrolBeacon(null, null, position, direction),
                SpawnPointKind.DeliveryBeacon => SpawnPointRecord.ForDeliveryBeacon(null, position, direction),
                SpawnPointKind.EvacDock => SpawnPointRecord.ForEvacDock(position, direction),
                SpawnPointKind.CargoDock => SpawnPointRecord.ForCargoDock(position, direction),
                _ => SpawnPointRecord.ForAntagonist(category, position, direction),
            };
        }
    }
}
