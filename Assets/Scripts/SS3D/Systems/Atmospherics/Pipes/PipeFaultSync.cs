using System;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Audio;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Server, while the simulation runs: tells every peer which pipes strain or have burst (atmospherics.md §8), and plays
    /// their sounds. <see cref="PipeFaults"/> decides; <see cref="AtmosSubSystem"/> owns the synced list.
    /// </summary>
    public sealed class PipeFaultSync
    {
        private const float PipePopVolume = 0.8f;
        private const float PipeGroanVolume = 0.7f;
        private const float PipeGroanSeconds = 6f;
        private const float PipeStrainMinRange = 1.5f;
        private const float PipeStrainMaxRange = 18f;
        private const float PipeBurstVolume = 1f;
        private const float PipeBurstMinRange = 2f;
        private const float PipeBurstMaxRange = 25f;

        // Above the floor tile, so the sound isn't muffled by the floor it runs under.
        private const float PipeSoundHeight = 0.2f;

        private const int LayersPerMap = 256;

        private readonly AtmosPipeSimulation _pipes;
        private readonly TileMap _map;
        private readonly AtmosLedgerSite _cells;

        // AtmosSubSystem's SyncDictionary. FishNet allows a field of that type only in a NetworkBehaviour.
        private readonly IDictionary<Vector3Int, PipeFault> _synced;
        private readonly Dictionary<Vector3Int, PipeCreak> _creaks = new();
        private readonly List<Vector3Int> _gone = new();

        private sealed class PipeCreak
        {
            public float NextPop;
            public float NextGroan;
        }

        /// <summary>Server: a pipe burst at this tile, on this layer. Raised after the atmos tick, so a listener may change tiles.</summary>
        [ProcessScoped("one process-wide subscriber, StructuralDamageSubSystem, from its OnAwake")]
        public static event Action<TileCoord, TileLayer> PipeRuptured;

        public PipeFaultSync(AtmosPipeSimulation pipes, TileMap map, AtmosLedgerSite cells, IDictionary<Vector3Int, PipeFault> synced)
        {
            _pipes = pipes;
            _map = map;
            _cells = cells;
            _synced = synced;
            Faults = new PipeFaults(pipes, map);
        }

        /// <summary>The pipes that strain or have burst.</summary>
        public PipeFaults Faults { get; }

        /// <summary>A pipe's name on the wire: its cell, and its layer and map in one number (the station's is the layer alone).</summary>
        public static Vector3Int KeyOf(TileCoord coord, TileLayer layer) =>
            new(coord.Grid.x, coord.Grid.y, (int)layer + (coord.MapId * LayersPerMap));

        /// <summary>What <see cref="KeyOf"/> named.</summary>
        public static (TileCoord Coord, TileLayer Layer) FromKey(Vector3Int key) =>
            (new TileCoord(key.z / LayersPerMap, key.x, key.y), (TileLayer)(key.z % LayersPerMap));

        /// <summary>
        /// Adds <paramref name="gas"/> to each line on this tile until it is at <paramref name="kpa"/> (console command
        /// and automation), at <paramref name="kelvin"/> if that is given. Returns how many lines are there.
        /// </summary>
        public int DebugFill(TileCoord coord, GasId gas, float kpa, float? kelvin = null)
        {
            int lines = 0;
            foreach (TileLayer layer in AtmosPipeConnectivity.GasPipeLayers)
            {
                if (!AtmosPipeConnectivity.TryGetSegment(_map, coord, layer, out PlacedTileObject pipe)
                    || !_pipes.Registry.TryGetNetworkForSegment(GasPipeSegmentKey.From(pipe), out GasPipeNetworkId id, out GasPipeNetworkRecord line))
                {
                    continue;
                }

                lines++;
                _pipes.SetKelvin(line, kelvin ?? line.Temperature, MatterAccount.Admin);
                float moles = AtmosPipeThermo.GetMolesForPressure(
                    kpa - line.GetPressure(_pipes.GasTypeCount), kelvin ?? line.Temperature, line.Volume);
                if (moles > 0f)
                {
                    _pipes.Ledger.TransferNow(MatterSite.External(MatterAccount.Admin), PipeReservoirs.Network(id),
                        _cells.ReagentOf(gas.Value), moles);
                    _pipes.SetKelvin(line, kelvin ?? line.Temperature, MatterAccount.Admin);
                }
            }

            return lines;
        }

        /// <summary>Closes a ruptured pipe. False when there is none there.</summary>
        public bool Repair(TileCoord coord, TileLayer layer)
        {
            if (!Faults.Repair(coord, layer))
                return false;

            Publish();
            return true;
        }

        /// <summary>After the tick: sounds, what changed for the clients, and the bursts, whose listeners may change tiles.</summary>
        public void Publish()
        {
            if (Faults.Entries.Count == 0 && _synced.Count == 0)
                return;

            _gone.Clear();
            foreach (KeyValuePair<Vector3Int, PipeFault> sent in _synced)
                _gone.Add(sent.Key);

            foreach (PipeFaults.Entry entry in Faults.Entries)
            {
                // One that is only recovering is silent and looks like any other pipe.
                if (!entry.Ruptured && !entry.Over)
                    continue;

                Vector3Int key = KeyOf(entry.Key.Coord, entry.Key.Layer);
                _gone.Remove(key);
                var fault = new PipeFault
                {
                    Stage = entry.Ruptured ? PipeFaultStage.Ruptured : PipeFaultStage.Straining,
                    Flow = GasCanister.ToLevel(entry.FlowMolesPerSecond),
                    Gas = entry.Gas,
                };
                if (!_synced.TryGetValue(key, out PipeFault sent) || sent.Stage != fault.Stage || sent.Flow != fault.Flow
                    || sent.Gas != fault.Gas)
                {
                    _synced[key] = fault;
                }

                if (!entry.Ruptured)
                    CreakPipe(key, entry);
            }

            foreach (Vector3Int key in _gone)
            {
                _synced.Remove(key);
                _creaks.Remove(key);
            }

            if (Faults.PendingBursts.Count == 0)
                return;

            PipeFaults.Entry[] bursts = new PipeFaults.Entry[Faults.PendingBursts.Count];
            for (int i = 0; i < bursts.Length; i++)
                bursts[i] = Faults.PendingBursts[i];

            Faults.ClearPendingBursts();
            foreach (PipeFaults.Entry burst in bursts)
            {
                PlayPipeSound(burst.Key.Coord, CanisterAudioTrackIds.Burst, PipeBurstVolume, PipeBurstMinRange, PipeBurstMaxRange);
                PipeRuptured?.Invoke(burst.Key.Coord, burst.Key.Layer);
            }
        }

        // As a straining canister sounds: pops that quicken, over a slow groan.
        private void CreakPipe(Vector3Int key, PipeFaults.Entry entry)
        {
            if (!_creaks.TryGetValue(key, out PipeCreak creak))
                _creaks[key] = creak = new PipeCreak();

            creak.NextPop -= AtmosConstants.TickInterval;
            creak.NextGroan -= AtmosConstants.TickInterval;
            if (creak.NextGroan <= 0f)
            {
                creak.NextGroan = PipeGroanSeconds;
                PlayPipeSound(entry.Key.Coord, AnyOf(CanisterAudioTrackIds.Groans), PipeGroanVolume, PipeStrainMinRange, PipeStrainMaxRange);
            }

            if (creak.NextPop <= 0f)
            {
                creak.NextPop = PipeStress.PopSeconds(entry.Strain);
                PlayPipeSound(entry.Key.Coord, AnyOf(CanisterAudioTrackIds.Pops), PipePopVolume, PipeStrainMinRange, PipeStrainMaxRange);
            }
        }

        private static string AnyOf(string[] clips) => clips[UnityEngine.Random.Range(0, clips.Length)];

        private static void PlayPipeSound(TileCoord coord, string clip, float volume, float minRange, float maxRange)
        {
            if (!SubSystems.TryGet(out AudioSubSystem audio))
                return;

            var position = new Vector3(coord.Grid.x, PipeSoundHeight, coord.Grid.y);
            TileMap map = TileMaps.MapWithId(coord.MapId);
            audio.PlayAudioSource(AudioType.Sfx, clip, map != null ? map.Frame.ToWorld(position) : position, null, false, volume,
                UnityEngine.Random.Range(0.92f, 1.08f), minRange, maxRange);
        }
    }
}
