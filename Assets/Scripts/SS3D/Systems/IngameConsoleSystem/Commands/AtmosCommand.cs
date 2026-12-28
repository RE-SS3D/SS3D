using System.Collections.Generic;
using SS3D.Core;
using SS3D.Permissions;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Entities;
using SS3D.Systems.Tile;

namespace SS3D.Systems.IngameConsoleSystem.Commands
{
    /// <summary>
    /// Console equivalent of <see cref="AtmosDebugController"/>'s GUI buttons (add heat/gas,
    /// wake a region) — that panel is OnGUI-only, so it's unreachable on a dedicated server or
    /// in the headless multiplayer test harness. It targets the calling player's own tile, or the room round it,
    /// since a debug/automation caller has no mouse to click a tile with.
    /// </summary>
    public class AtmosCommand : Command
    {
        private const string Room = "room";
        private const string OwnTile = "tile";

        private IReadOnlyList<Subcommand> _subcommands;

        public override string Name => "atmos";
        public override CommandCategory Category => CommandCategory.Debug;
        public override string Description => "Add heat or gas to your room or tile, fill pipes, or wake atmos cells";
        public override ServerRoleTypes AccessLevel => ServerRoleTypes.Administrator;
        public override CommandType Type => CommandType.Server;
        public override string Example => "gas plasma 10";

        public override IReadOnlyList<Subcommand> Subcommands => _subcommands ??= new[]
        {
            new Subcommand("heat", "Heat every tile of your room, or only yours", PerformHeat, P.Float("kelvin"),
                P.Choice("where", Room, OwnTile).Default(Room)),
            new Subcommand("gas", "Add moles of a gas, spread over your room or on your tile", PerformGas,
                P.Choice("gas", "oxygen", "nitrogen", "carbondioxide", "plasma", "watervapour", "smoke"), P.Float("moles"),
                P.Choice("where", Room, OwnTile).Default(Room)),
            new Subcommand("pipe", "Fill the pipes on your tile up to a pressure, and heat their gas", PerformPipe, P.Float("kpa"),
                P.Choice("gas", "oxygen", "nitrogen", "carbondioxide", "plasma", "watervapour", "smoke").Default("nitrogen"),
                P.Float("kelvin").Range(3, 10000).Optional()),
            new Subcommand("wake", "Wake atmos cells around your tile", PerformWake, P.Int("radius")),
        };

        private static CommandResult PerformHeat(CommandContext context, CommandArgs args)
        {
            if (!TryGetTile(context, out AtmosSubSystem atmos, out TileCoord coord, out CommandResult error))
            {
                return error;
            }

            float deltaKelvin = args.Float("kelvin");
            List<TileCoord> tiles = TilesOf(args.Text("where"), coord);
            foreach (TileCoord tile in tiles)
            {
                atmos.DebugAddHeat(tile, deltaKelvin);
            }

            return CommandResult.Success($"Added {deltaKelvin:F0} K {Described(tiles, coord)}");
        }

        private static CommandResult PerformGas(CommandContext context, CommandArgs args)
        {
            if (!TryGetTile(context, out AtmosSubSystem atmos, out TileCoord coord, out CommandResult error))
            {
                return error;
            }

            float moles = args.Float("moles");
            List<TileCoord> tiles = TilesOf(args.Text("where"), coord);
            foreach (TileCoord tile in tiles)
            {
                atmos.DebugAddGas(tile, GasFromName(args.Text("gas")), moles / tiles.Count);
            }

            return CommandResult.Success($"Added {moles:F1} mol {Described(tiles, coord)}");
        }

        private static CommandResult PerformPipe(CommandContext context, CommandArgs args)
        {
            if (!TryGetTile(context, out AtmosSubSystem atmos, out TileCoord coord, out CommandResult error))
            {
                return error;
            }

            float kpa = args.Float("kpa");
            int lines = atmos.PipeFaultSync?.DebugFill(coord, GasFromName(args.Text("gas")), kpa,
                args.Has("kelvin") ? args.Float("kelvin") : null) ?? 0;
            return lines > 0
                ? CommandResult.Success($"Filled {lines} line(s) at {coord.Grid.x},{coord.Grid.y} up to {kpa:F0} kPa")
                : CommandResult.Error("no pipes on your tile");
        }

        private static CommandResult PerformWake(CommandContext context, CommandArgs args)
        {
            if (!TryGetTile(context, out AtmosSubSystem atmos, out TileCoord coord, out CommandResult error))
            {
                return error;
            }

            int radius = args.Int("radius");
            atmos.DebugWakeRegion(coord, radius);
            return CommandResult.Success($"Woke radius {radius} at {coord.Grid.x},{coord.Grid.y}");
        }

        // The room as gas sees it, a door always its edge; only the caller's tile where there is no room (outside, or too big).
        private static List<TileCoord> TilesOf(string where, TileCoord coord)
        {
            var tiles = new List<TileCoord>();
            if (where == Room)
            {
                AtmosRoomFlood.Collect(SubSystems.Get<TileSubSystem>().QueryService, coord, tiles);
            }

            if (tiles.Count == 0 || tiles.Count >= AtmosRoomFlood.MaxCells)
            {
                tiles.Clear();
                tiles.Add(coord);
            }

            return tiles;
        }

        private static string Described(List<TileCoord> tiles, TileCoord coord) =>
            tiles.Count > 1 ? $"over the room's {tiles.Count} tiles" : $"at {coord.Grid.x},{coord.Grid.y}";

        private static bool TryGetTile(CommandContext context, out AtmosSubSystem atmos, out TileCoord coord, out CommandResult error)
        {
            atmos = null;
            coord = default;
            error = default;

            Entity entity = context.CallerEntity;
            if (entity == null)
            {
                error = CommandResult.Error("you have no body to target from — embark first");
                return false;
            }

            TileSubSystem tileSubSystem = SubSystems.Get<TileSubSystem>();
            atmos = SubSystems.Get<AtmosSubSystem>();
            if (tileSubSystem?.QueryService == null || tileSubSystem.CurrentMap == null || atmos == null)
            {
                error = CommandResult.Error("Atmos or tile system not ready");
                return false;
            }

            coord = tileSubSystem.QueryService.WorldToTile(entity.Transform.position);
            return true;
        }

        /// <summary>Names match the <c>gas</c> choice list; the registry has already rejected anything else.</summary>
        private static GasId GasFromName(string name)
        {
            return name switch
            {
                "oxygen" => AtmosConstants.Oxygen,
                "nitrogen" => AtmosConstants.Nitrogen,
                "carbondioxide" => AtmosConstants.CarbonDioxide,
                "watervapour" => AtmosConstants.WaterVapour,
                "smoke" => AtmosConstants.TobaccoSmoke,
                _ => AtmosConstants.Plasma,
            };
        }
    }
}
