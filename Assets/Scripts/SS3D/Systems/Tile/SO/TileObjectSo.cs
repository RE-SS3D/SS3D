using System.Collections.Generic;
using SS3D.Data.AssetDatabases;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// ScriptableObject that should be used for every tile object.
    /// </summary>
    [CreateAssetMenu(fileName = "TileObjectSo", menuName = "TileMap/TileObjectSo", order = 0)]
    public class TileObjectSo : GenericObjectSo
    {
        public TileLayer layer;

        [Tooltip("Specify the generic type. Used for finding matching adjacencies.")]
        public TileObjectGenericType genericType;

        [Tooltip("Specify the specific type. Used for setting which generics can connect (e.g. wooden tables only connect to each other).")]
        public TileObjectSpecificType specificType;

        // Dimensions that the object should use
        public int width = 1;
        public int height = 1;

        // Whether or not a wall mount is large
        public bool isLarge;

        [Tooltip("Extra height applied when the object is placed on the tile grid. Used for inset floor furniture such as vents.")]
        public float placementYOffset;

        [Tooltip("FurnitureTop: a small machine that stands on a table (microwave, blender, cell charger). Its prefab's base is at y = 0; FurnitureStacking raises it onto the table, and stands it on the floor when the table is gone. The map editor only places it on a table.")]
        public bool tabletop;

        [Tooltip("FurnitureBase: the height of the top that tabletop machines stand on. Set it on finished tables; 0 for everything else.")]
        public float surfaceHeight;

        [Tooltip("The map editor may set it at any angle (drag to turn): one-off furniture and small machines such as chairs, lockers, plants and consoles. Leave off for fixed or big structures (sinks, beds, tubes, tanks), atmos machines and anything that joins its neighbours.")]
        public bool freeRotation;

        [Tooltip("FurnitureBase objects take structural damage. Set for every non-indestructible furniture asset by SS3D → Structural Damage → Run Content Prefab Recipes; tables use their material automatically.")]
        public bool structuralDamageEnabled;

        [Tooltip("Never takes structural damage, from any source (e.g. the nuke). Every other tile object must be damageable; AssetAudit TileObjectDamageAuditTests checks it.")]
        public bool indestructible;

        [Tooltip("No blast breaks the hull plating under this furniture. A hull hole clears everything on its tile, indestructible or not, so what must survive every blast needs both (the nuke, the supermatter crystal).")]
        public bool holdsPlating;

        [Tooltip("Max structural HP. 0 = use StructuralIntegrityRules defaults.")]
        public float structuralMaxIntegrity;

        [Tooltip("False for structures air passes through: a girder or an unwelded plated girder (construction.md §6). Read by TileOccupancyEvaluator.")]
        public bool airtight = true;

        [Tooltip("False for structures you can see through: a bare girder (construction.md §6). Read by TileOccupancyEvaluator and VisionSubSystem; windows are see-through by type.")]
        public bool blocksVision = true;

        [Tooltip("Furniture: a walking creature can't pass it (lockers, machines, tanks, counters). A tabletop machine blocks only when it stands on the floor. Leave off for what it walks under (tables, chairs) or over (vents, pads). A Draggable one blocks where it stands, not where it was placed (npcs.md §8). AssetAudit WalkerBlockingAuditTests checks every FurnitureBase asset.")]
        public bool blocksWalkers;

        [Tooltip("Furniture a creature walks under but a MULEbot can't: tables, seats. Needless with blocksWalkers, which stops both. Leave off for what lies flat on the floor (vents, pads, belts). AssetAudit WalkerBlockingAuditTests checks it.")]
        public bool blocksRollers;

        /// <summary>A machine as wide as its tile can't pass it (bots.md §3a).</summary>
        public bool StopsRollers => blocksWalkers || blocksRollers;

        [Tooltip("Reinforced walls and windows: repairable, never deconstructed or built (construction.md §9, D10).")]
        public bool reinforced;

        [Tooltip("No wall, window or door may be built on this furniture's tile, e.g. the supermatter crystal (electricity.md §2).")]
        public bool blocksWalls;

        [Tooltip("Sound and debris material when this differs from what genericType and specificType imply, e.g. a window typed as a steel wall.")]
        public StructuralMaterialOverride impactMaterial;

        [Tooltip("A machine: working, hitting or breaking it throws bolts, nuts, gears and springs as well as sheet scraps. Leave off for plain steel (walls, tables, lockers, chairs, tanks). Doors count without it (StructuralMaterials.HasMechanism).")]
        public bool hasMechanism;

        [Tooltip("What a floor sounds like underfoot (Turf and Plenum layers). Set it on the floor asset; FootstepSounds picks the clips.")]
        public FootstepSurface footstepSurface;

        [Tooltip("FurnitureBase: it sits in the floor, under a FloorInsetLid (a vent, a scrubber). It can't share a tile with natural ground.")]
        public bool sitsInFloor;

        [Tooltip("Turf: natural ground (grass, dirt). It stands higher than a laid floor and would bury what sits in the floor, so neither goes on the other.")]
        public bool naturalGround;

        /// <summary>
        /// World position for a tile grid anchor, including any placement height offset.
        /// </summary>
        public Vector3 GetPlacedWorldPosition(Vector3 gridPosition)
        {
            gridPosition.y += placementYOffset;
            return gridPosition;
        }

        /// <summary>Whether the object covers more than its anchor cell.</summary>
        public bool IsMultiTile => width > 1 || height > 1;

        /// <summary>
        /// The cells the object covers, as offsets from its anchor cell (the cell it is placed on, which is also
        /// where it saves). Facing North the model extends from the anchor toward its local -X (<see cref="width"/>
        /// cells) and -Z (<see cref="height"/> cells); the footprint turns with the model around the anchor.
        /// Multi-cell objects only turn to cardinals: a diagonal gives the anchor alone.
        /// </summary>
        public List<Vector2Int> GetGridOffsetList(Direction dir)
        {
            List<Vector2Int> gridOffsetList = new List<Vector2Int>(width * height);

            if (!TileHelper.IsCardinalDirection(dir))
            {
                gridOffsetList.Add(Vector2Int.zero);
                return gridOffsetList;
            }

            for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < height; z++)
                {
                    // Local (-x, -z) under the Y rotation PlacedTileObject gives the model.
                    gridOffsetList.Add(dir switch
                    {
                        Direction.East => new Vector2Int(-z, x),
                        Direction.South => new Vector2Int(x, z),
                        Direction.West => new Vector2Int(z, -x),
                        _ => new Vector2Int(-x, -z),
                    });
                }
            }
            return gridOffsetList;
        }

        // Reading a Unity object's name builds a new string each time, and every look at a wall's tile asks this.
        [System.NonSerialized]
        private ObjectAssetReference _windowKnownFor;

        [System.NonSerialized]
        private bool _isWindow;

        /// <summary>A window or its frame, by its name (<see cref="TileOccupancyEvaluator.IsWindowName"/>).</summary>
        public bool IsWindow
        {
            get
            {
                if (_windowKnownFor is null || !ReferenceEquals(_windowKnownFor, PrefabAsset))
                {
                    _isWindow = TileOccupancyEvaluator.IsWindowName(NameString);
                    _windowKnownFor = PrefabAsset;
                }

                return _isWindow;
            }
        }

        [System.NonSerialized]
        private ObjectAssetReference _hullKnownFor;

        [System.NonSerialized]
        private bool _isHull;

        /// <summary>A shuttle's hull wall or window, by its name (<see cref="ShuttleHullRules.IsHull(string)"/>); false without a prefab.</summary>
        public bool IsHull
        {
            get
            {
                if (_hullKnownFor is null || !ReferenceEquals(_hullKnownFor, PrefabAsset))
                {
                    _isHull = PrefabAsset != null && ShuttleHullRules.IsHull(NameString);
                    _hullKnownFor = PrefabAsset;
                }

                return _isHull;
            }
        }
    }
}