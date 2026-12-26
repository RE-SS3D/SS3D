using System;
using SS3D.Core;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>What a gas analyzer was pointed at.</summary>
    public enum GasAnalyzerSubjectKind : byte
    {
        Air = 0,
        Canister = 1,
        Tank = 2,
        Line = 3,
    }

    /// <summary>
    /// What a gas analyzer reads (/tg/ <c>return_analyzable_air</c>, atmospherics.md §4): a gas canister, a handheld tank,
    /// the line behind a pipe or a pipe device, or else the air over a tile. Server side: clients never hold these moles.
    /// </summary>
    public sealed class GasAnalyzerSubject
    {
        private const float LitresPerUnit = 1000f;

        private readonly GameObject _object;

        /// <summary>The tile whose air it reads, and the spot in that grid's own coordinates: a shuttle's moves with it.</summary>
        private readonly TileCoord _tile;
        private readonly Vector3 _spot;

        private GasAnalyzerSubject(GasAnalyzerSubjectKind kind, GameObject target, TileCoord tile = default, Vector3 spot = default)
        {
            Kind = kind;
            _object = target;
            _tile = tile;
            _spot = spot;
        }

        public GasAnalyzerSubjectKind Kind { get; }

        /// <summary>False once what it was pointed at is gone; the air over a tile never is.</summary>
        public bool Exists => Kind == GasAnalyzerSubjectKind.Air || _object != null;

        public Vector3 Position => _object != null ? _object.transform.position : TileMaps.FrameOf(_tile.MapId).ToWorld(_spot);

        public static GasAnalyzerSubject AirAt(Vector3 point)
        {
            TileCoord tile = TileMaps.TileUnder(point);
            return new GasAnalyzerSubject(GasAnalyzerSubjectKind.Air, null, tile, TileMaps.FrameOf(tile.MapId).ToMap(point));
        }

        /// <summary>
        /// The gas <paramref name="target"/> holds, or null when it holds none of its own. Works on a client too, which knows
        /// what a thing is but not what is in it.
        /// </summary>
        public static GasAnalyzerSubject Of(IInteractionTarget target)
        {
            GameObject held = target is IGameObjectProvider provider ? provider.GameObject : (target as Component)?.gameObject;
            if (held == null)
                return null;

            GasAnalyzerSubjectKind? kind = null;
            if (held.TryGetComponent(out GasCanister canister))
                kind = canister.IsBurst ? null : GasAnalyzerSubjectKind.Canister;
            else if (held.TryGetComponent(out GasTankItemExtension _))
                kind = GasAnalyzerSubjectKind.Tank;
            else if (held.TryGetComponent(out IAtmosPipeElement _) || TryGetPipe(held, out PlacedTileObject _))
                kind = GasAnalyzerSubjectKind.Line;

            return kind == null ? null : new GasAnalyzerSubject(kind.Value, held);
        }

        /// <summary>Server: fills what the snapshot says about the gas. An empty or missing gas reads zero.</summary>
        public void Read(ref GasAnalyzerInterfaceSnapshot snapshot)
        {
            GasPanelRow[] rows = GasPanelReadings.BuildRows();
            var moles = new float[rows.Length];
            snapshot.Kind = Kind;
            snapshot.Gases = rows;
            snapshot.TemperatureKelvin = AtmosConstants.StandardTemperature;
            snapshot.VolumeLitres = 0f;
            float pressure = 0f;
            switch (Kind)
            {
                case GasAnalyzerSubjectKind.Canister:
                    snapshot.Subject = "Gas canister";
                    if (_object.GetComponent<GasCanister>().Contents is { } contents)
                    {
                        Copy(contents.Moles, moles, rows);
                        pressure = contents.PressureKpa;
                        snapshot.TemperatureKelvin = contents.Temperature;
                        snapshot.VolumeLitres = contents.Volume * LitresPerUnit;
                    }

                    break;
                case GasAnalyzerSubjectKind.Tank:
                    pressure = ReadTank(ref snapshot, moles, rows);
                    break;
                case GasAnalyzerSubjectKind.Line:
                    snapshot.Subject = "Pipe";
                    if (TryGetLine(_object, out GasPipeNetworkRecord line))
                    {
                        Copy(line.Moles, moles, rows);
                        pressure = line.GetPressure(AtmosConstants.DefaultGasCount);
                        snapshot.Subject = MeterInterfaceController.FormatLine(line);
                        snapshot.TemperatureKelvin = line.Temperature;
                        snapshot.VolumeLitres = line.Volume * LitresPerUnit;
                    }

                    break;
                default:
                    pressure = ReadAir(ref snapshot, moles, rows);
                    break;
            }

            float total = 0f;
            foreach (float amount in moles)
                total += amount;

            var fractions = new float[rows.Length];
            for (int i = 0; i < fractions.Length; i++)
                fractions[i] = total > 0f ? moles[i] / total : 0f;

            snapshot.Moles = total;
            snapshot.Reading = new GasLineReading { PressureKpa = total > 0f ? pressure : 0f, Fractions = fractions };
            snapshot.Hazards = Kind == GasAnalyzerSubjectKind.Air ? Judge(snapshot) : AirAlarmState.None;
        }

        /// <summary>What the air alarms' limits (<see cref="AirHazard"/>) say about a reading of the air.</summary>
        public static AirAlarmState Judge(in GasAnalyzerInterfaceSnapshot snapshot) => AirHazard.Evaluate(new AtmosAreaSample(
            1,
            snapshot.Reading.PressureKpa,
            Share(snapshot, AtmosConstants.Oxygen),
            Share(snapshot, AtmosConstants.Nitrogen),
            Share(snapshot, AtmosConstants.CarbonDioxide),
            Share(snapshot, AtmosConstants.Plasma),
            snapshot.TemperatureKelvin));

        private static float Share(in GasAnalyzerInterfaceSnapshot snapshot, GasId gas)
        {
            for (int i = 0; i < snapshot.Gases.Length && i < snapshot.Reading.Fractions.Length; i++)
            {
                if (snapshot.Gases[i].Id == gas.Value)
                    return snapshot.Reading.Fractions[i];
            }

            return 0f;
        }

        private float ReadTank(ref GasAnalyzerInterfaceSnapshot snapshot, float[] moles, GasPanelRow[] rows)
        {
            GasTankItemExtension tank = _object.GetComponent<GasTankItemExtension>();
            snapshot.Subject = _object.TryGetComponent(out Item item) ? item.Name : "Gas tank";
            if (tank.IsBurst)
                return 0f;

            // Its volume is tuned to give /tg/'s moles, so it is not shown as litres.
            GasTankMix mix = tank.Contents;
            Put(moles, rows, AtmosConstants.Oxygen, mix.OxygenMoles);
            Put(moles, rows, AtmosConstants.CarbonDioxide, mix.CarbonDioxideMoles);
            Put(moles, rows, AtmosConstants.Plasma, mix.PlasmaMoles);
            snapshot.TemperatureKelvin = mix.Temperature;
            return tank.PressureKpa;
        }

        private float ReadAir(ref GasAnalyzerInterfaceSnapshot snapshot, float[] moles, GasPanelRow[] rows)
        {
            snapshot.Subject = "Air";
            snapshot.VolumeLitres = AtmosConstants.CellVolume * LitresPerUnit;
            if (!SubSystems.TryGet(out AtmosSubSystem atmos) || atmos.Simulation == null
                || !atmos.Simulation.TryGetCellTemperature(_tile, out float kelvin))
                return 0f;

            for (int i = 0; i < rows.Length; i++)
                moles[i] = atmos.Simulation.GetMoles(_tile, new GasId(rows[i].Id));

            snapshot.TemperatureKelvin = kelvin;
            return atmos.Simulation.GetCellPressure(_tile);
        }

        private static bool TryGetPipe(GameObject held, out PlacedTileObject pipe) =>
            held.TryGetComponent(out pipe) && AtmosPipeConnectivity.IsGasPipeLayer(pipe.Layer);

        private static bool TryGetLine(GameObject held, out GasPipeNetworkRecord line)
        {
            line = null;
            if (!SubSystems.TryGet(out AtmosSubSystem atmos) || atmos.PipeRegistry == null)
                return false;

            if (held.TryGetComponent(out IAtmosPipeElement element))
            {
                // A pump, filter or mixer with one side loose still reads the side that has a pipe.
                GasPipeNetworkId id;
                if (element is IPartlyPipedDevice device)
                    id = device.AnyPortNetwork;
                else if (!element.TryGetConnectedNetwork(out id))
                    return false;

                return atmos.PipeRegistry.TryGetNetwork(id, out line);
            }

            return TryGetPipe(held, out PlacedTileObject pipe)
                && atmos.PipeRegistry.TryGetNetworkForSegment(GasPipeSegmentKey.From(pipe), out _, out line);
        }

        private static void Copy(float[] from, float[] to, GasPanelRow[] rows)
        {
            for (int i = 0; i < rows.Length; i++)
                to[i] = rows[i].Id < from.Length ? from[rows[i].Id] : 0f;
        }

        private static void Put(float[] moles, GasPanelRow[] rows, GasId gas, float amount)
        {
            int index = Array.FindIndex(rows, row => row.Id == gas.Value);
            if (index >= 0)
                moles[index] = amount;
        }
    }
}
