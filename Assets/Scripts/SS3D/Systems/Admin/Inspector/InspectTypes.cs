using System;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Admin.Inspector
{
    // What the admin inspector sends between client and server (Documents/architecture/2026-12_admin-inspector.md).
    // Plain structs of public fields so FishNet writes them without custom serializers.

    public enum InspectTargetKind : byte
    {
        None = 0,
        Object = 1,
        Tile = 2,
    }

    /// <summary>What an admin inspects: a spawned network object by id, or a tile (Decision 5).</summary>
    public struct InspectTarget : IEquatable<InspectTarget>
    {
        public InspectTargetKind Kind;
        public int ObjectId;
        public TileCoord Tile;

        public static InspectTarget ForObject(int objectId) => new() { Kind = InspectTargetKind.Object, ObjectId = objectId };

        public static InspectTarget ForTile(TileCoord tile) => new() { Kind = InspectTargetKind.Tile, Tile = tile };

        public bool IsValid => Kind != InspectTargetKind.None;

        /// <summary>A short stable key, used by the admin log to find a target's lines.</summary>
        public string LogKey => Kind switch
        {
            InspectTargetKind.Object => "o:" + ObjectId,
            InspectTargetKind.Tile => $"t:{Tile.MapId}:{Tile.Grid.x}:{Tile.Grid.y}",
            _ => "-",
        };

        public bool Equals(InspectTarget other) =>
            Kind == other.Kind && ObjectId == other.ObjectId && Tile.Equals(other.Tile);

        public override bool Equals(object obj) => obj is InspectTarget other && Equals(other);

        public override int GetHashCode() => HashCode.Combine((int)Kind, ObjectId, Tile);
    }

    public enum InspectTab : byte
    {
        Overview = 0,
        Fields = 1,
        Log = 2,
    }

    /// <summary>How the client draws a row, and which part of <see cref="InspectValue"/> an edit of it sends.</summary>
    public enum InspectRowType : byte
    {
        /// <summary>A label and a value; editable rows take text.</summary>
        Text = 0,
        /// <summary>A switch. Value "1" or "0"; an edit sends <see cref="InspectValue.Bool"/>.</summary>
        Toggle = 1,
        /// <summary>One of <see cref="InspectRow.Options"/>. Value is the index; an edit sends <see cref="InspectValue.Int"/>.</summary>
        Choice = 2,
        /// <summary>A number between <see cref="InspectRow.Min"/> and <see cref="InspectRow.Max"/>; an edit sends <see cref="InspectValue.Float"/>.</summary>
        Number = 3,
        /// <summary>Another thing; a click inspects <see cref="InspectRow.Link"/>.</summary>
        Link = 4,
        /// <summary>A bar at <see cref="InspectRow.Fraction"/> with Value as its words.</summary>
        Meter = 5,
        /// <summary>A button. Sends its key with no value.</summary>
        Action = 6,
        /// <summary>
        /// A search, drawn from the client's own catalog: Hint names it (<see cref="InspectCatalogs"/>; empty for items). An
        /// edit sends the picked id in <see cref="InspectValue.Text"/> and, when <see cref="InspectRow.Max"/> is over 1, a count
        /// in <see cref="InspectValue.Int"/>.
        /// </summary>
        Search = 7,
        /// <summary>
        /// A thing held, as a cell: Label its name, Value its count, Hint its item id; a click inspects <see cref="InspectRow.Link"/>,
        /// and its × sends the key with no value (removes it).
        /// </summary>
        Cell = 8,
        /// <summary>
        /// One layer of a tile: Label the slot, Value what stands there (empty: nothing), Hint the catalog its swap searches,
        /// Link the object. Swap or + sends the key with the picked id, as a <see cref="Search"/> does; × sends the key plus
        /// <see cref="InspectCatalogs.RemoveSuffix"/> with no value.
        /// </summary>
        Layer = 9,
        /// <summary>A tag: Label its words, Tone its colour (ok, warn, danger, info); its × sends the key with no value.</summary>
        Tag = 10,
    }

    [Flags]
    public enum InspectRowFlags : byte
    {
        None = 0,
        Editable = 1,
        /// <summary>An admin changed it this round and hasn't undone it: the dot and the undo arrow.</summary>
        Edited = 2,
        /// <summary>Gib, Explode, Delete: the client asks twice.</summary>
        Danger = 4,
        /// <summary>A replicated field (All fields).</summary>
        Synced = 8,
        /// <summary>A field only the server holds (All fields).</summary>
        ServerOnly = 16,
        /// <summary>An action that is unavailable right now.</summary>
        Disabled = 32,
        /// <summary>The action a section asks for (Heal all): the white plate.</summary>
        Primary = 64,
    }

    public struct InspectRow
    {
        public InspectRowType Type;
        /// <summary>Stable id of an editable row or action (<c>item.delete</c>, <c>f:0:_welded</c>); empty when read-only.</summary>
        public string Key;
        public string Label;
        public string Value;
        /// <summary>A type or unit shown small after the label or value.</summary>
        public string Hint;
        public string[] Options;
        public float Min;
        public float Max;
        public float Fraction;
        public InspectTarget Link;
        public InspectRowFlags Flags;
        /// <summary>With <see cref="InspectRowFlags.Edited"/>: the log entry the row's undo arrow reverses.</summary>
        public int UndoId;
        /// <summary>
        /// Icon name from the bible's icon set (dress.js): a button's, a link's (what it leads to), a tag's, a layer's; on a
        /// value row it leads the name (a number row with one is drawn with a bar, as the bible's damage rows). May be empty.
        /// </summary>
        public string Icon;
        /// <summary>A meter's, tag's or bar's colour: ok, warn, danger, info or atmos. May be empty.</summary>
        public string Tone;
    }

    /// <summary>One machine-style section of Overview, or one component in All fields.</summary>
    public struct InspectSection
    {
        public string Title;
        /// <summary>Icon name from the bible's icon set (dress.js), e.g. <c>door</c>.</summary>
        public string Icon;
        /// <summary>Category colour (access, power, atmos, medical, trade, danger).</summary>
        public string Category;
        public InspectRow[] Rows;
        /// <summary>Rows left out by the caps.</summary>
        public int Omitted;
    }

    public enum InspectUndoState : byte
    {
        /// <summary>Spawns, deletes, actions and undos themselves.</summary>
        None = 0,
        Available = 1,
        Undone = 2,
    }

    public struct InspectLogLine
    {
        public int Id;
        /// <summary>Server time, HH:mm.</summary>
        public string Time;
        public string Admin;
        public string Text;
        public InspectUndoState Undo;
    }

    public struct InspectSnapshot
    {
        public InspectTarget Target;
        public InspectTab Tab;
        public string Name;
        public string Subtitle;
        public string Icon;
        public string Category;
        /// <summary>Short status words for the header chip (Bolted, Locked, Alive); may be empty.</summary>
        public string Status;
        public string StatusTone;
        /// <summary>The status chip's icon name (lock, heartSolid); may be empty.</summary>
        public string StatusIcon;
        public InspectSection[] Sections;
        /// <summary>The footer's buttons (Jump to, Duplicate, Delete), the same on every tab.</summary>
        public InspectRow[] Foot;
        public InspectLogLine[] Log;
        /// <summary>Total fields and log lines, for the tab labels.</summary>
        public int FieldCount;
        public int LogCount;
    }

    /// <summary>A new value for an editable row. Only the part its <see cref="InspectRowType"/> names is read.</summary>
    public struct InspectValue
    {
        public bool Bool;
        public int Int;
        public float Float;
        public string Text;

        public static InspectValue Of(bool value) => new() { Bool = value, Int = value ? 1 : 0, Float = value ? 1f : 0f };

        public static InspectValue Of(int value) => new() { Int = value, Float = value, Bool = value != 0 };

        public static InspectValue Of(float value) => new() { Float = value, Int = (int)value, Bool = value != 0f };

        public static InspectValue Of(string value) => new() { Text = value };
    }

    public enum InspectRefusal : byte
    {
        NotAdmin = 0,
        RateLimited = 1,
        NoSuchTarget = 2,
        NoSuchRow = 3,
        BadValue = 4,
        CannotUndo = 5,
        Failed = 6,
    }

    /// <summary>The catalogs a search row names in its Hint, and the key a layer row's × sends.</summary>
    public static class InspectCatalogs
    {
        /// <summary>Items from the Items asset database.</summary>
        public const string Items = "";

        /// <summary>Access levels, by their <c>AccessLevel</c> name.</summary>
        public const string Access = "access";

        /// <summary>Kinds of body (<see cref="Npc.EntityKinds"/>): human, and every creature and bot.</summary>
        public const string Bodies = "body";

        /// <summary>Tile objects; followed by a <see cref="TileLayer"/> name for one layer's only.</summary>
        public const string TilePrefix = "tile:";

        /// <summary>A layer row's key plus this removes what stands on the layer.</summary>
        public const string RemoveSuffix = ".x";

        public static string Tiles(TileLayer layer) => TilePrefix + layer;

        /// <summary>True when <paramref name="catalog"/> names tiles; <paramref name="layer"/> is null for every layer.</summary>
        public static bool TryParseTiles(string catalog, out TileLayer? layer)
        {
            layer = null;
            if (catalog == null || !catalog.StartsWith(TilePrefix, StringComparison.Ordinal))
            {
                return false;
            }

            if (Enum.TryParse(catalog.Substring(TilePrefix.Length), out TileLayer parsed))
            {
                layer = parsed;
            }

            return true;
        }
    }
}
