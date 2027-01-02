using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Roles;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>
    /// Toolbar and library icon paths for the map editor UI.
    /// Icons are SVG assets imported as UI Toolkit <see cref="VectorImage"/>s.
    /// </summary>
    [CreateAssetMenu(menuName = "SS3D/Map Editor/Icons", fileName = "MapEditorIcons")]
    public sealed class MapEditorIconsSo : ScriptableObject
    {
        public static class Paths
        {
            private const string Root = "Assets/Art/Icons/map-editor/";

            public const string Select = Root + "select.svg";
            public const string Construct = Root + "construct.svg";
            public const string Move = Root + "move.svg";
            public const string Dropper = Root + "dropper.svg";
            public const string Delete = Root + "trash.svg";
            public const string Room = Root + "room.svg";
            public const string Undo = Root + "undo.svg";
            public const string Redo = Root + "redo.svg";
            public const string SaveMap = Root + "saveAs.svg";
            public const string OpenMap = Root + "openMap.svg";
            public const string RotateLeft = Root + "rotateLeft.svg";
            public const string RotateRight = Root + "rotateRight.svg";
            public const string ZoomIn = Root + "zoomIn.svg";
            public const string ZoomOut = Root + "zoomOut.svg";
            public const string PanelExpand = Root + "chevronUp.svg";
            public const string PanelCollapse = Root + "chevronDown.svg";
            public const string ResetView = Root + "resetPosition.svg";
            public const string Layers = Root + "layers.svg";
            public const string EyeOff = Root + "eyeOff.svg";
            public const string Lightbulb = Root + "lightbulb.svg";
            public const string Camera = Root + "camera.svg";
            public const string Settings = Root + "settings.svg";
            public const string Search = Root + "search.svg";
            public const string Warning = Root + "warning.svg";
            public const string ModeUpper = Root + "chevronUp.svg";
            public const string ModeLower = Root + "chevronDown.svg";
            public const string ModeItems = Root + "box.svg";
            public const string ModeScripting = Root + "script.svg";
            public const string ModeSubstances = External + "lorc/erlenmeyer.svg";

            // The Templates tool: its button, then what TemplateKind lists.
            public const string Templates = External + "delapouite/stamper.svg";
            public const string TemplateCommand = External + "delapouite/captain-hat-profile.svg";
            public const string TemplateMedical = External + "delapouite/medicines.svg";
            public const string TemplateSecurity = External + "lorc/handcuffs.svg";
            public const string TemplateCargo = External + "delapouite/cargo-crate.svg";
            public const string TemplateService = External + "delapouite/broom.svg";
            public const string TemplateGeneral = Root + "grid.svg";
            public const string TemplateEvacuation = External + "delapouite/exit-door.svg";
            public const string TemplateMining = External + "delapouite/mining-helmet.svg";
            public const string TemplateShuttle = External + "delapouite/space-shuttle.svg";
            public const string TemplateOfficial = External + "delapouite/round-star.svg";
            public const string TemplateSeats = External + "delapouite/office-chair.svg";
            public const string TemplateRename = Root + "edit.svg";
            public const string TemplateSaveOver = Root + "quicksave.svg";
            public const string TemplateDoor = Root + "door.svg";

            // Spawn Points library slots (game-icons.net glyphs, tinted per spawn kind in USS).
            private const string External = "Assets/Art/Icons/External/";
            public const string SpawnTraitor = External + "delapouite/spy.svg";
            public const string SpawnMalfunctioningAI = External + "lorc/android-mask.svg";

            // The character window's job symbols, which job and Nuclear Operatives markers share.
            public const string JobSymbols = "Assets/Art/Icons/Lobby/Jobs/Job Symbols/";
            public const string SpawnNuclearOperatives = JobSymbols + "Syndicate.png";

            public static string JobSymbol(string jobName) => JobSymbols + JobRoster.IconIdOf(jobName) + ".png";

            /// <summary>Every job symbol the Spawn Points palette shows; the baker fills <c>_jobSymbols</c> from it.</summary>
            public static IEnumerable<string> SpawnJobSymbols =>
                MapEditorSpawnCatalog.DefaultJobNames.Select(JobSymbol).Append(SpawnNuclearOperatives);
        }

        [Header("Baked references (filled by SS3D/Map Editor/Bake Icons for player builds)")]
        [SerializeField] private VectorImage _select;
        [SerializeField] private VectorImage _construct;
        [SerializeField] private VectorImage _move;
        [SerializeField] private VectorImage _dropper;
        [SerializeField] private VectorImage _delete;
        [SerializeField] private VectorImage _room;
        [SerializeField] private VectorImage _templates;
        [SerializeField] private VectorImage _undo;
        [SerializeField] private VectorImage _redo;
        [SerializeField] private VectorImage _saveMap;
        [SerializeField] private VectorImage _openMap;
        [SerializeField] private VectorImage _rotateLeft;
        [SerializeField] private VectorImage _rotateRight;
        [SerializeField] private VectorImage _zoomIn;
        [SerializeField] private VectorImage _zoomOut;
        [SerializeField] private VectorImage _panelExpand;
        [SerializeField] private VectorImage _panelCollapse;
        [SerializeField] private VectorImage _resetView;
        [SerializeField] private VectorImage _layers;
        [SerializeField] private VectorImage _eyeOff;
        [SerializeField] private VectorImage _lightbulb;
        [SerializeField] private VectorImage _camera;
        [SerializeField] private VectorImage _settings;
        [SerializeField] private VectorImage _search;
        [SerializeField] private VectorImage _warning;
        [SerializeField] private VectorImage _modeUpper;
        [SerializeField] private VectorImage _modeLower;
        [SerializeField] private VectorImage _modeItems;
        [SerializeField] private VectorImage _modeScripting;
        [SerializeField] private VectorImage _modeSubstances;
        /// <summary>One per distinct <see cref="MapEditorSubTab.IconPath"/> and <c>TemplateKind.IconPaths</c>; the baker fills it from both.</summary>
        [SerializeField] private List<BakedIcon> _subTabIcons = new();
        [SerializeField] private VectorImage _spawnTraitor;
        [SerializeField] private VectorImage _spawnMalfunctioningAI;
        /// <summary>One per <see cref="Paths.SpawnJobSymbols"/>.</summary>
        [SerializeField] private List<BakedSprite> _jobSymbols = new();

        public VectorImage GetToolIcon(MapEditorTool tool) =>
            tool switch
            {
                MapEditorTool.Select => Resolve(_select, Paths.Select),
                MapEditorTool.Edit => Resolve(_construct, Paths.Construct),
                MapEditorTool.Move => Resolve(_move, Paths.Move),
                MapEditorTool.Dropper => Resolve(_dropper, Paths.Dropper),
                MapEditorTool.Delete => Resolve(_delete, Paths.Delete),
                MapEditorTool.Room => Resolve(_room, Paths.Room),
                MapEditorTool.Templates => Resolve(_templates, Paths.Templates),
                _ => null,
            };

        public VectorImage GetModeIcon(MapEditorMode mode) =>
            mode switch
            {
                MapEditorMode.Upper => Resolve(_modeUpper, Paths.ModeUpper),
                MapEditorMode.Lower => Resolve(_modeLower, Paths.ModeLower),
                MapEditorMode.Items => Resolve(_modeItems, Paths.ModeItems),
                MapEditorMode.Scripting => Resolve(_modeScripting, Paths.ModeScripting),
                MapEditorMode.Substances => Resolve(_modeSubstances, Paths.ModeSubstances),
                _ => null,
            };

        public VectorImage GetSubcategoryIcon(MapEditorSubcategory subcategory) =>
            MapEditorSubTabs.TryGet(subcategory, out MapEditorSubTab row) ? ResolveBaked(row.IconPath) : null;

        /// <summary>
        /// Library icon for a spawn catalog key: a job's symbol from the character window, or the map pin when it has none.
        /// Default when the key isn't a spawn's.
        /// </summary>
        public Background GetSpawnIcon(string spawnAssetName)
        {
            string symbolPath = SymbolPath(spawnAssetName);
            foreach (BakedSprite symbol in _jobSymbols)
            {
                if (symbol.Image != null && string.Equals(symbol.Path, symbolPath, StringComparison.Ordinal))
                    return Background.FromSprite(symbol.Image);
            }

            VectorImage glyph = GetSpawnGlyph(spawnAssetName);
            return glyph != null ? Background.FromVectorImage(glyph) : default;
        }

        /// <summary>The job symbol of a job or Nuclear Operatives key; null for any other spawn.</summary>
        private static string SymbolPath(string spawnAssetName)
        {
            if (!MapEditorSpawnCatalog.TryDecode(spawnAssetName, out SpawnPoints.SpawnPointKind kind, out string jobName,
                    out SpawnPoints.AntagonistSpawnCategory category))
                return null;

            return kind switch
            {
                SpawnPoints.SpawnPointKind.Job => Paths.JobSymbol(jobName),
                SpawnPoints.SpawnPointKind.Antagonist when category == SpawnPoints.AntagonistSpawnCategory.NuclearOperatives =>
                    Paths.SpawnNuclearOperatives,
                _ => null,
            };
        }

        private VectorImage GetSpawnGlyph(string spawnAssetName)
        {
            if (!MapEditorSpawnCatalog.TryDecode(spawnAssetName, out SpawnPoints.SpawnPointKind kind, out _,
                    out SpawnPoints.AntagonistSpawnCategory category))
                return null;

            if (kind is SpawnPoints.SpawnPointKind.PatrolBeacon or SpawnPoints.SpawnPointKind.DeliveryBeacon)
                return GetSubcategoryIcon(MapEditorSubcategory.Patrol);

            if (kind == SpawnPoints.SpawnPointKind.Creature)
                return GetCreatureIcon(MapEditorSpawnCatalog.TryDecodeCreature(spawnAssetName, out string creatureId) ? creatureId : null);

            if (kind == SpawnPoints.SpawnPointKind.Antagonist)
                return category switch
                {
                    SpawnPoints.AntagonistSpawnCategory.Traitor => Resolve(_spawnTraitor, Paths.SpawnTraitor),
                    SpawnPoints.AntagonistSpawnCategory.MalfunctioningAI => Resolve(_spawnMalfunctioningAI, Paths.SpawnMalfunctioningAI),
                    _ => GetSubcategoryIcon(MapEditorSubcategory.SpawnPoints),
                };

            return GetSubcategoryIcon(MapEditorSubcategory.SpawnPoints);
        }

        /// <summary>
        /// Library icon for an NPC catalog id: its catalog entry's own glyph, or the Creatures tab's piranha when it has none
        /// (the carp).
        /// </summary>
        public VectorImage GetCreatureIcon(string creatureId)
        {
            VectorImage own = MapEditorSpawnCatalog.CreatureIcon(creatureId);
            return own != null ? own : GetSubcategoryIcon(MapEditorSubcategory.Creatures);
        }

        public VectorImage Undo => Resolve(_undo, Paths.Undo);
        public VectorImage Redo => Resolve(_redo, Paths.Redo);
        public VectorImage SaveMap => Resolve(_saveMap, Paths.SaveMap);
        public VectorImage OpenMap => Resolve(_openMap, Paths.OpenMap);
        public VectorImage RotateLeft => Resolve(_rotateLeft, Paths.RotateLeft);
        public VectorImage RotateRight => Resolve(_rotateRight, Paths.RotateRight);
        public VectorImage ZoomIn => Resolve(_zoomIn, Paths.ZoomIn);
        public VectorImage ZoomOut => Resolve(_zoomOut, Paths.ZoomOut);
        public VectorImage PanelExpand => Resolve(_panelExpand, Paths.PanelExpand);
        public VectorImage PanelCollapse => Resolve(_panelCollapse, Paths.PanelCollapse);
        public VectorImage ResetView => Resolve(_resetView, Paths.ResetView);
        public VectorImage Layers => Resolve(_layers, Paths.Layers);
        public VectorImage Camera => Resolve(_camera, Paths.Camera);
        public VectorImage Settings => Resolve(_settings, Paths.Settings);
        public VectorImage Search => Resolve(_search, Paths.Search);
        /// <summary>Map Check's cell under the view tools.</summary>
        public VectorImage Warning => Resolve(_warning, Paths.Warning);

        /// <summary>
        /// Icon for the floating reveal button, visible only while the HUD is hidden (toggled via
        /// the F7 hotkey — the toolbar no longer has an explicit Hide UI button).
        /// </summary>
        public VectorImage ShowUi => Resolve(_eyeOff, Paths.EyeOff);
        public VectorImage RealLighting => Resolve(_lightbulb, Paths.Lightbulb);

        /// <summary>The icon at a path the baker lists: a sub-tab's or the Templates tool's.</summary>
        public VectorImage At(string path) => ResolveBaked(path);

        private VectorImage ResolveBaked(string path)
        {
            foreach (BakedIcon icon in _subTabIcons)
            {
                if (icon.Image != null && string.Equals(icon.Path, path, StringComparison.Ordinal))
                    return icon.Image;
            }

            return MapEditorIconLoader.Load(path);
        }

        [Serializable]
        public struct BakedIcon
        {
            public string Path;
            public VectorImage Image;
        }

        [Serializable]
        public struct BakedSprite
        {
            public string Path;
            public Sprite Image;
        }

        private static VectorImage Resolve(VectorImage baked, string path) =>
            baked != null ? baked : MapEditorIconLoader.Load(path);
    }
}
