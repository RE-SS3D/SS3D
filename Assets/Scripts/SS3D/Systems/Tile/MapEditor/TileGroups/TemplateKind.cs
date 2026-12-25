using SS3D.Systems.Tile.MapEditor;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SS3D.Systems.Tile.MapEditor.TileGroups
{
    /// <summary>
    /// A heading the Templates tool lists templates under: a department for a room, a job for a shuttle. Its
    /// <see cref="Style"/> names its colour (MapEditor.uss, <c>map-editor-tpl--*</c>).
    /// </summary>
    public sealed class TemplateKind
    {
        private TemplateKind(TileGroupUse use, string id, string iconPath, string style)
        {
            Use = use;
            Id = id;
            IconPath = iconPath;
            Style = style;
        }

        /// <summary>Every kind, in the order the tool shows them; the last of each use takes what has no kind of its own.</summary>
        public static readonly IReadOnlyList<TemplateKind> All = new[]
        {
            new TemplateKind(TileGroupUse.Room, "Command", MapEditorIconsSo.Paths.TemplateCommand, "command"),
            new TemplateKind(TileGroupUse.Room, "Medical", MapEditorIconsSo.Paths.TemplateMedical, "medical"),
            new TemplateKind(TileGroupUse.Room, "Security", MapEditorIconsSo.Paths.TemplateSecurity, "security"),
            new TemplateKind(TileGroupUse.Room, "Engineering", MapEditorIconsSo.Paths.Settings, "engineering"),
            new TemplateKind(TileGroupUse.Room, "Science", MapEditorIconsSo.Paths.ModeSubstances, "science"),
            new TemplateKind(TileGroupUse.Room, "Cargo", MapEditorIconsSo.Paths.TemplateCargo, "cargo"),
            new TemplateKind(TileGroupUse.Room, "Service", MapEditorIconsSo.Paths.TemplateService, "service"),
            new TemplateKind(TileGroupUse.Room, "General", MapEditorIconsSo.Paths.TemplateGeneral, "general"),
            new TemplateKind(TileGroupUse.Shuttle, "Evacuation", MapEditorIconsSo.Paths.TemplateEvacuation, "evacuation"),
            new TemplateKind(TileGroupUse.Shuttle, "Cargo", MapEditorIconsSo.Paths.TemplateCargo, "cargo"),
            new TemplateKind(TileGroupUse.Shuttle, "Mining", MapEditorIconsSo.Paths.TemplateMining, "mining"),
            new TemplateKind(TileGroupUse.Shuttle, "Other", MapEditorIconsSo.Paths.TemplateShuttle, "shuttle"),
        };

        /// <summary>The icons the Templates tool uses, for the baker (player builds can't load by path).</summary>
        public static IEnumerable<string> IconPaths => All.Select(kind => kind.IconPath).Concat(new[]
        {
            MapEditorIconsSo.Paths.Room, MapEditorIconsSo.Paths.TemplateOfficial, MapEditorIconsSo.Paths.TemplateSeats,
            MapEditorIconsSo.Paths.TemplateRename, MapEditorIconsSo.Paths.TemplateSaveOver, MapEditorIconsSo.Paths.TemplateDoor,
            MapEditorIconsSo.Paths.Delete,
        });

        public TileGroupUse Use { get; }
        public string Id { get; }
        public string IconPath { get; }
        public string Style { get; }

        public static IEnumerable<TemplateKind> Of(TileGroupUse use) => All.Where(kind => kind.Use == use);

        /// <summary>The kind called <paramref name="id"/>, or the use's catch-all for one it doesn't have (an older file has none).</summary>
        public static TemplateKind Get(TileGroupUse use, string id) =>
            Of(use).FirstOrDefault(kind => string.Equals(kind.Id, id, StringComparison.OrdinalIgnoreCase)) ?? Of(use).Last();
    }
}
