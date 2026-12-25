using FishNet.Broadcast;
using System;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.TileGroups
{
    /// <summary>Client → server: which templates are saved? Answered with <see cref="TileGroupListReply"/>.</summary>
    [Serializable]
    public struct TileGroupListRequest : IBroadcast
    {
    }

    /// <summary>
    /// Client → server: what would a template of these cells be? A client's own copy of the map holds no setup and may be
    /// short of a chunk, so the server reads the box. Answered with <see cref="TileGroupPreviewReply"/>.
    /// </summary>
    [Serializable]
    public struct TileGroupPreviewRequest : IBroadcast
    {
        public Vector2Int[] Cells;
        public TileGroupUse Use;

        /// <summary>Comes back with the answer, so a client can tell a late one from the one it waits for.</summary>
        public int Id;
    }

    /// <summary>Server → client: the box as a template.</summary>
    [Serializable]
    public struct TileGroupPreviewReply : IBroadcast
    {
        public int Id;

        /// <summary>Its picture, size and seats; <see cref="TileGroupSummary.Kinds"/> is null when nothing can be made of the box.</summary>
        public TileGroupSummary Template;

        /// <summary>Its south-west cell on the map.</summary>
        public Vector2Int Corner;

        /// <summary>The doors a shuttle could dock by, on the map.</summary>
        public Vector2Int[] Doors;

        /// <summary>Why nothing can be made of it.</summary>
        public string Refusal;
    }

    /// <summary>Client → server: save what stands on these cells as a template, over one already called that.</summary>
    [Serializable]
    public struct TileGroupSaveRequest : IBroadcast
    {
        public string Name;
        public Vector2Int[] Cells;
        public TileGroupUse Use;
        public string Kind;

        /// <summary>The door a shuttle docks by, on the map.</summary>
        public Vector2Int Dock;

        /// <summary>The template this one takes the place of, when it was saved over under another name; else empty.</summary>
        public string Over;
    }

    /// <summary>What to do with a saved template.</summary>
    public enum TileGroupEdit : byte
    {
        Delete = 0,
        Rename = 1,
        MakeOfficial = 2,
        MakeUnofficial = 3,
    }

    /// <summary>Client → server: delete a saved template, rename it, or change whether it ships with the game.</summary>
    [Serializable]
    public struct TileGroupEditRequest : IBroadcast
    {
        public string Name;
        public TileGroupEdit Edit;
        public string NewName;
    }

    /// <summary>Server → client: every saved template.</summary>
    [Serializable]
    public struct TileGroupListReply : IBroadcast
    {
        /// <summary>Null when the request was refused: the list the client has stays.</summary>
        public TileGroupSummary[] Groups;

        /// <summary>What came of a save or an edit, for a toast; empty when there is nothing to say.</summary>
        public string Notice;

        /// <summary>The template just saved, which the client opens; else empty.</summary>
        public string Saved;

        /// <summary>This server may change official templates (<see cref="TileGroupStore.CanEditOfficial"/>).</summary>
        public bool CanEditOfficial;
    }

    /// <summary>A saved template as the tool lists it and the preview draws it.</summary>
    [Serializable]
    public struct TileGroupSummary
    {
        public string Name;
        public Vector2Int Size;
        public TileGroupUse Use;
        public string Kind;
        public int Seats;
        public bool Official;

        /// <summary>A <see cref="TileGroupCellKind"/> per cell of the bounding box, row by row from the south-west.</summary>
        public byte[] Kinds;

        public static TileGroupSummary Of(TileGroup group)
        {
            Vector2Int size = Vector2Int.Min(Vector2Int.Max(group.size, Vector2Int.zero), Vector2Int.one * TileGroupCapture.MaxSide);
            byte[] kinds = new byte[size.x * size.y];
            foreach (TileGroupCell cell in group.cells)
            {
                if (cell.cell.x >= 0 && cell.cell.y >= 0 && cell.cell.x < size.x && cell.cell.y < size.y)
                    kinds[cell.cell.y * size.x + cell.cell.x] = (byte)cell.kind;
            }

            return new TileGroupSummary
            {
                Name = group.name,
                Size = size,
                Use = group.use,
                Kind = TemplateKind.Get(group.use, group.kind).Id,
                Seats = group.seats,
                Official = group.official,
                Kinds = kinds,
            };
        }

        internal static TileGroupSummary Of(TileGroupOutline outline)
        {
            byte[] kinds = new byte[outline.Size.x * outline.Size.y];
            foreach (System.Collections.Generic.KeyValuePair<Vector2Int, TileGroupCellKind> cell in outline.Kinds)
                kinds[(cell.Key.y - outline.Corner.y) * outline.Size.x + cell.Key.x - outline.Corner.x] = (byte)cell.Value;

            return new TileGroupSummary { Size = outline.Size, Seats = outline.Seats, Kinds = kinds };
        }

        public TileGroupCellKind KindAt(int x, int y)
        {
            int index = y * Size.x + x;
            return x >= 0 && y >= 0 && x < Size.x && Kinds != null && index < Kinds.Length ? (TileGroupCellKind)Kinds[index] : TileGroupCellKind.Outside;
        }
    }
}
