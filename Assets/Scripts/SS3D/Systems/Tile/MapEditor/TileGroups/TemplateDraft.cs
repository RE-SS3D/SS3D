using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.TileGroups
{
    /// <summary>Client: a box on the map on its way to becoming a template, as the Templates tool's save form holds it.</summary>
    public sealed class TemplateDraft
    {
        private readonly Dictionary<TileGroupUse, string> _kinds = new();

        /// <param name="over">The template to save over; null for a new one.</param>
        public TemplateDraft(TileGroupUse use, string kind, TileGroupSummary? over)
        {
            Use = over?.Use ?? use;
            _kinds[Use] = over?.Kind ?? kind;
            Over = over?.Name;
            Name = Over ?? string.Empty;
        }

        public Vector2Int[] Cells { get; private set; } = Array.Empty<Vector2Int>();
        public TileGroupUse Use { get; private set; }

        /// <summary>The kind picked for its use; each use keeps its own while you switch between them.</summary>
        public TemplateKind Kind => _kinds.TryGetValue(Use, out string kind) ? TemplateKind.Get(Use, kind) : TemplateKind.Of(Use).First();

        public string Name { get; set; }

        /// <summary>The template being saved over; null for a new one.</summary>
        public string Over { get; }

        /// <summary>The answer the server's reading of the box must carry.</summary>
        public int PreviewId { get; private set; }

        /// <summary>What the server made of the box; null while it is asked.</summary>
        public TileGroupPreviewReply? Preview { get; private set; }

        /// <summary>The doors the shuttle could dock by, on the map.</summary>
        public IReadOnlyList<Vector2Int> Doors => Use == TileGroupUse.Shuttle ? Preview?.Doors ?? Array.Empty<Vector2Int>() : Array.Empty<Vector2Int>();

        /// <summary>The door picked, on the map.</summary>
        public Vector2Int? Dock { get; private set; }

        /// <summary>Everything but the name is there.</summary>
        public bool IsReady => Preview is { Template: { Kinds: not null } } && (Use == TileGroupUse.Room || Dock != null);

        public void SetCells(IEnumerable<Vector2Int> cells) => Cells = cells.ToArray();

        public void SetUse(TileGroupUse use) => Use = use;

        public void SetKind(TemplateKind kind) => _kinds[Use] = kind.Id;

        /// <summary>The box is asked about again; its picture stays up until the answer.</summary>
        public void Ask(int id) => PreviewId = id;

        /// <summary>Takes the server's answer, if it is the one waited for. A single door is picked by itself.</summary>
        public bool Answer(TileGroupPreviewReply reply)
        {
            if (reply.Id != PreviewId)
                return false;

            Preview = reply;
            if (Doors.Count == 1)
                Dock = Doors[0];
            else if (Dock is { } dock && !Doors.Contains(dock))
                Dock = null;
            return true;
        }

        public bool PickDoor(Vector2Int cell)
        {
            if (!Doors.Contains(cell))
                return false;

            Dock = cell;
            return true;
        }
    }
}
