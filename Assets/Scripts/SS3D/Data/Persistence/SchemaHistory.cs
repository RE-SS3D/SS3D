namespace SS3D.Data.Persistence
{
    /// <summary>
    /// What each <see cref="PersistenceEnvelope.schemaVersion"/> added, oldest first. The map tools read it as
    /// <c>Tools/maps/schema_fields.json</c> (SS3D/Maps/Regenerate Map Tool Tables): when a map saved by an older build
    /// is merged onto a newer one, a field the older build didn't know takes the newer side's value instead of reading
    /// as deleted. A field is named <c>record.field</c>: <c>object</c> is a placed tile object or item, <c>chunk</c> a
    /// tile chunk, <c>spawn</c> a spawn point, <c>area</c> a room, and <c>setup.key</c> one entry of an object's setup; a key ending in
    /// <c>*</c> is every key starting with what comes before it.
    /// </summary>
    public static class SchemaHistory
    {
        public readonly struct Change
        {
            public readonly int Version;
            public readonly string[] Fields;
            public readonly string Note;

            public Change(int version, string[] fields, string note)
            {
                Version = version;
                Fields = fields;
                Note = note;
            }
        }

        public static readonly Change[] Changes =
        {
            new(2, new[] { "object.id" },
                "Placed tile objects and items carry their prefab id beside the name. Version 1 saves load by name."),
            new(3, new[] { "object.setup" },
                "Placed objects and items carry their authored setup (device settings, locks, container contents). "
                + "No setup entry means the prefab default."),
            new(4, new[] { "chunk.floorPaint" },
                "Tile chunks carry floorPaint, the colour of each floor square. Older saves have none: unpainted."),
            new(5, new string[0],
                "The supply crate is a tile object. Older saves list it as an item and it is placed as furniture on load "
                + "(ItemToFurnitureMigration)."),
            new(6, new string[0],
                "A disposal pipe keeps its two ends, a three-way join is a junction piece, and a unit or outlet stands on a "
                + "pipe's end. An older save keeps two ends of each join, and a unit or outlet partway along a run is off "
                + "the pipe until re-laid."),
            new(7, new[] { "spawn.beaconName", "spawn.nextBeacon" },
                "Spawn points carry beaconName and nextBeacon, and kind 3 is a patrol beacon. An older build drops the "
                + "beacons' names and reads them as crew spawns."),
            new(8, new[] { "setup.smesCells" },
                "An SMES built from a machine frame saves which cells it holds. An older build ignores the key and gives "
                + "it the mapped SMES's high-capacity cells."),
            new(9, new[] { "setup.container:*" },
                "A machine built from a frame saves the board and parts it holds, cells included, as the contents of its "
                + "parts container (MachineComponentParts, setup key container:<its container>); which parts, not a cell's "
                + "charge. An SMES's charge is its panel's setup (smes, chargePercent), set once its cells arrive. smesCells "
                + "is no longer written; a schema 8 save's is still read, and its cells take the SMES's megacell slots "
                + "(SmesBattery.RestoreSetup). An older build ignores the parts container's key and gives the machine the "
                + "mapped machine's parts."),
            new(10, new[] { "area.needsNoPower" },
                "A room can need no power (needsNoPower, a shuttle's): everything in it runs without an APC. Older saves "
                + "have none: every room needs power. An older build ignores it, and the room is dark."),
            new(11, new string[0],
                "A container's saved contents say whether it comes with its type's preset (preset: 1 on, 2 off), and list "
                + "only what was added to it. An older save that lists contents holds exactly those; one that lists none "
                + "gets the preset. An older build ignores it and packs no preset."),
        };
    }
}
