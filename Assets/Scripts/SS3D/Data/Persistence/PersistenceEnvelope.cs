using System;
using System.Collections.Generic;

namespace SS3D.Data.Persistence
{
    [Serializable]
    public class PersistenceEnvelope
    {
        /// <summary>
        /// 2: placed tile objects and items carry their prefab <c>id</c> beside the name. Version 1 saves load by name.
        /// 3: placed objects and items carry their authored <c>setup</c> (device settings, locks, container contents).
        /// Older saves need no migration: no setup entry means the prefab default.
        /// 4: tile chunks carry <c>floorPaint</c>, the colour of each floor square. Older saves have none: unpainted.
        /// 5: the supply crate is a tile object. Older saves list it as an item and it is placed as furniture on load
        /// (<c>ItemToFurnitureMigration</c>).
        /// 6: a disposal pipe keeps its two ends, a three-way join is a junction piece, and a unit or outlet stands on a
        /// pipe's end. An older save keeps two ends of each join, and a unit or outlet partway along a run is off the pipe
        /// until re-laid.
        /// 7: spawn points carry <c>beaconName</c> and <c>nextBeacon</c>, and kind 3 is a patrol beacon. An older build
        /// drops the beacons' names and reads them as crew spawns.
        /// 8: an SMES built from a machine frame saves which cells it holds (setup key <c>smesCells</c>). An older build
        /// ignores the key and gives it the mapped SMES's high-capacity cells.
        /// 9: a machine built from a frame saves the board and parts it holds, cells included, as the contents of its parts
        /// container (<c>MachineComponentParts</c>, setup key <c>container:&lt;its container&gt;</c>); which parts, not a
        /// cell's charge. An SMES's charge is its panel's setup (<c>smes</c>, <c>chargePercent</c>), set once its cells
        /// arrive. <c>smesCells</c>
        /// is no longer written; a schema 8 save's is still read, and its cells take the SMES's megacell slots
        /// (<c>SmesBattery.RestoreSetup</c>). An older build ignores the parts container's key and gives the machine the
        /// mapped machine's parts.
        /// </summary>
        public const int CurrentSchemaVersion = 9;

        /// <summary>
        /// A template saved by a newer build: it still loads, but settings that build added may be missing here.
        /// </summary>
        public static bool IsNewerThanThisBuild(int schemaVersion) => schemaVersion > CurrentSchemaVersion;

        public const string StationTemplateType = "station-template";

        public const string ServerMetaType = "server-meta";

        public int schemaVersion;

        public string envelopeType;

        public string createdAt;

        public string gameVersion;

        public List<PersistenceChunk> chunks = new();
    }
}
