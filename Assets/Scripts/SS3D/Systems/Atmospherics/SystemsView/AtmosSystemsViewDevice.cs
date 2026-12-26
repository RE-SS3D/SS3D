using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Tile;
using UnityEngine;
using static SS3D.Systems.Atmospherics.SystemsView.AtmosSystemsViewCodes;

namespace SS3D.Systems.Atmospherics.SystemsView
{
    /// <summary>What a badge of the Atmos view says of a device (<see cref="AtmosSystemsViewSource"/>).</summary>
    public struct AtmosSystemsViewDevice
    {
        public AtmosPortControllerBase Port;
        public TileCoord Coord;
        public byte Slot;
        public byte Kind;
        public byte State;
        public Direction Facing;

        public Vector2Int Tile => Coord.Grid;

        /// <summary>A port's badge code, state and place; false for a port the view has no badge for.</summary>
        public static bool TryDescribe(IAtmosPortDevice port, out AtmosSystemsViewDevice device)
        {
            device = default;
            if (port is not AtmosPortControllerBase controller || controller == null
                || !controller.TryGetComponent(out PlacedTileObject placed))
                return false;

            byte kind = controller switch
            {
                VentController => KindVent,
                ScrubberController { IsAirIntake: true } => KindIntake,
                ScrubberController => KindScrubber,
                AtmosPumpController => KindPump,
                AtmosValveController => KindValve,
                AtmosFilterController => KindFilter,
                AtmosMixerController => KindMixer,
                _ => 0,
            };
            if (kind == 0)
                return false;

            byte switchState = !controller.IsEnabled ? Off : !controller.IsPowered() ? NoPower : On;
            byte mode = controller switch
            {
                ScrubberController scrubber => IsSiphoning(scrubber) ? ModeSiphon : ModeScrub,
                AtmosPumpController pump => pump.Regulation == PumpRegulation.Volume ? ModeVolume : ModePressure,
                _ => 0,
            };
            bool sideOnLeft = controller is AtmosThreeWayDeviceBase threeWay && threeWay.SideOnLeft;
            device = new AtmosSystemsViewDevice
            {
                Port = controller,
                Coord = new TileCoord(placed.MapId, placed.WorldOrigin),
                Slot = (byte)placed.Layer,
                Kind = kind,
                State = State(switchState, mode, sideOnLeft),
                Facing = placed.Direction,
            };
            return true;
        }

        /// <summary>The air alarm's panic settings: flat out on every gas.</summary>
        private static bool IsSiphoning(ScrubberController scrubber)
        {
            scrubber.GetFilterStates(out bool o2, out bool n2, out bool co2, out bool toxins);
            return scrubber.FlowRate >= AtmosPortConstants.ScrubberMaxFlowRate && o2 && n2 && co2 && toxins;
        }
    }
}
