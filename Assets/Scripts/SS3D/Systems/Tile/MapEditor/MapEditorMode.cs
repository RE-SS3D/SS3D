namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>
    /// The palette's five tabs (creative-mode §2). Labels and rail order live in <see cref="MapEditorSubTabs"/>.
    /// </summary>
    public enum MapEditorMode
    {
        Upper,
        Lower,
        Items,
        Scripting,
        /// <summary>Liquids, gases and the starting air: what fills a room rather than stands in it.</summary>
        Substances,
    }

    /// <summary>
    /// A palette sub-tab ID. Every fact about a sub-tab is a row in <see cref="MapEditorSubTabs"/>.
    /// Values are explicit and serialized into <c>MapEditorCatalog.asset</c>: never renumber or reuse one.
    /// The 0–20 range belonged to the retired taxonomy and stays unused. A sub-tab that moves to another tab keeps its number
    /// (Liquids and Starting Air moved to Substances on 2026-12-20).
    /// </summary>
    public enum MapEditorSubcategory
    {
        // Upper
        Floors = 100,
        WallsAndWindows = 101,
        Doors = 102,
        WallMounts = 103,
        Furniture = 104,
        Machines = 105,
        Decals = 106,
        /// <summary>Colours for each square of a floor tile (<c>FloorPaint</c>); painted, not placed.</summary>
        FloorPaint = 107,
        /// <summary>Panelling on wall faces (<c>WallPanels</c>); painted onto walls, not placed.</summary>
        WallPanels = 108,
        /// <summary>Balls of liquid that float over the floor until the round runs again (<c>Liquids/</c>). Under Substances.</summary>
        Liquids = 109,

        // Lower
        Subfloor = 200,
        Cables = 201,
        GasPipes = 202,
        DisposalPipes = 203,

        // Items
        Tools = 300,
        MaterialsAndParts = 301,
        Clothing = 302,
        Medical = 303,
        FoodAndDrink = 304,
        Devices = 305,
        Weapons = 306,
        Misc = 307,
        /// <summary>Seeds, fertilisers and a gardener's tools; what grows is Food &amp; Drink.</summary>
        Botany = 308,
        /// <summary>Things other things go in: beakers and bottles, buckets, boxes.</summary>
        Containers = 309,

        // Scripts
        SpawnPoints = 400,
        Rooms = 401,
        /// <summary>Gas markers that set a room's air at round start. Under Substances.</summary>
        StartingAir = 402,
        Creatures = 403,
        /// <summary>Bots' patrol beacons; the Patrol view draws the routes between them.</summary>
        Patrol = 404,

        // Substances (with Liquids and Starting Air)
        /// <summary>Clouds of gas that float over the floor until the round runs again (<c>Gases/</c>).</summary>
        Gases = 500,
    }
}
