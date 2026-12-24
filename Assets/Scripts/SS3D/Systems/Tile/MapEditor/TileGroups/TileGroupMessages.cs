using FishNet.Broadcast;
using System;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.TileGroups
{
    /// <summary>Client → server: which tile groups are saved? Answered with <see cref="TileGroupListReply"/>.</summary>
    [Serializable]
    public struct TileGroupListRequest : IBroadcast
    {
    }

    /// <summary>Client → server: save what stands on these cells as a group, over one already called that.</summary>
    [Serializable]
    public struct TileGroupSaveRequest : IBroadcast
    {
        public string Name;
        public Vector2Int[] Cells;
    }

    /// <summary>Client → server: delete a saved group.</summary>
    [Serializable]
    public struct TileGroupDeleteRequest : IBroadcast
    {
        public string Name;
    }

    /// <summary>Server → client: every saved group.</summary>
    [Serializable]
    public struct TileGroupListReply : IBroadcast
    {
        /// <summary>Null when the request was refused: the list the client has stays.</summary>
        public TileGroupSummary[] Groups;

        /// <summary>What came of a save or a delete, for a toast; empty when there is nothing to say.</summary>
        public string Notice;
    }

    /// <summary>A saved group as the panel lists it and the preview draws it.</summary>
    [Serializable]
    public struct TileGroupSummary
    {
        public string Name;
        public Vector2Int Size;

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

            return new TileGroupSummary { Name = group.name, Size = size, Kinds = kinds };
        }

        public TileGroupCellKind KindAt(int x, int y)
        {
            int index = y * Size.x + x;
            return Kinds != null && index < Kinds.Length ? (TileGroupCellKind)Kinds[index] : TileGroupCellKind.Outside;
        }
    }
}
