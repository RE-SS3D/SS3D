using System;
using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Audio;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>Pipes that strain and burst (atmospherics.md §8): <see cref="Pipes.PipeFaults"/> on the server, shown by everyone.</summary>
    public sealed partial class AtmosSubSystem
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

        /// <summary>
        /// The pipes in trouble, keyed by tile and layer (<see cref="PipeFaultKey"/>), for every client, late joiners too. One
        /// list instead of state on each pipe: a station has thousands of pipes and a handful of these.
        /// </summary>
        private readonly SyncDictionary<Vector3Int, PipeFault> _syncedPipeFaults = new();
        private readonly Dictionary<Vector3Int, PipeCreak> _pipeCreaks = new();
        private readonly List<Vector3Int> _pipeFaultsGone = new();

        private PipeFaults _pipeFaults;

        private sealed class PipeCreak
        {
            public float NextPop;
            public float NextGroan;
        }

        /// <summary>Server: a pipe burst at this tile, on this layer. Raised after the atmos tick, so a listener may change tiles.</summary>
        public static event Action<TileCoord, TileLayer> PipeRuptured;

        /// <summary>Server: the pipes that strain or have burst; null before the simulation starts.</summary>
        public PipeFaults PipeFaults => _pipeFaults;

        /// <summary>The same as every peer sees them. Keys are <see cref="PipeFaultKey"/>.</summary>
        public IReadOnlyDictionary<Vector3Int, PipeFault> SyncedPipeFaults => _syncedPipeFaults.Collection;

        public static Vector3Int PipeFaultKey(TileCoord coord, TileLayer layer) => new(coord.Grid.x, coord.Grid.y, (int)layer);

        /// <summary>
        /// Server: adds <paramref name="gas"/> to each line on this tile until it is at <paramref name="kpa"/> (console command
        /// and automation), at <paramref name="kelvin"/> if that is given. Returns how many lines are there.
        /// </summary>
        public int DebugFillPipes(TileCoord coord, GasId gas, float kpa, float? kelvin = null)
        {
            if (!IsServerInitialized || _pipeSimulation == null || LedgerSite == null || !SubSystems.TryGet(out TileSubSystem tiles))
                return 0;

            int lines = 0;
            foreach (TileLayer layer in AtmosPipeConnectivity.GasPipeLayers)
            {
                if (!AtmosPipeConnectivity.TryGetSegment(tiles.CurrentMap, coord, layer, out PlacedTileObject pipe)
                    || !_pipeRegistry.TryGetNetworkForSegment(GasPipeSegmentKey.From(pipe), out GasPipeNetworkId id, out GasPipeNetworkRecord line))
                {
                    continue;
                }

                lines++;
                _pipeSimulation.SetKelvin(line, kelvin ?? line.Temperature, MatterAccount.Admin);
                float moles = AtmosPipeThermo.GetMolesForPressure(
                    kpa - line.GetPressure(_pipeSimulation.GasTypeCount), kelvin ?? line.Temperature, line.Volume);
                if (moles > 0f)
                {
                    _pipeSimulation.Ledger.TransferNow(MatterSite.External(MatterAccount.Admin), PipeReservoirs.Network(id),
                        LedgerSite.ReagentOf(gas.Value), moles);
                    _pipeSimulation.SetKelvin(line, kelvin ?? line.Temperature, MatterAccount.Admin);
                }
            }

            return lines;
        }

        /// <summary>Server: closes a ruptured pipe. False when there is none there.</summary>
        public bool ServerRepairPipe(TileCoord coord, TileLayer layer)
        {
            if (!IsServerInitialized || _pipeFaults == null || !_pipeFaults.Repair(coord, layer))
                return false;

            PublishPipeFaults();
            return true;
        }

        private void StartPipeFaultView()
        {
            if (!TryGetComponent(out PipeFaultView _))
                gameObject.AddComponent<PipeFaultView>();
        }

        private void ResetPipeFaults()
        {
            _pipeFaults = null;
            _pipeCreaks.Clear();
            if (IsServerInitialized && _syncedPipeFaults.Count > 0)
                _syncedPipeFaults.Clear();
        }

        // After the tick: sounds, what changed for the clients, and the bursts, whose listeners may change tiles.
        private void PublishPipeFaults()
        {
            if (_pipeFaults == null || (_pipeFaults.Entries.Count == 0 && _syncedPipeFaults.Count == 0))
                return;

            _pipeFaultsGone.Clear();
            foreach (KeyValuePair<Vector3Int, PipeFault> sent in _syncedPipeFaults)
                _pipeFaultsGone.Add(sent.Key);

            foreach (PipeFaults.Entry entry in _pipeFaults.Entries)
            {
                // One that is only recovering is silent and looks like any other pipe.
                if (!entry.Ruptured && !entry.Over)
                    continue;

                Vector3Int key = PipeFaultKey(entry.Key.Coord, entry.Key.Layer);
                _pipeFaultsGone.Remove(key);
                var fault = new PipeFault
                {
                    Stage = entry.Ruptured ? PipeFaultStage.Ruptured : PipeFaultStage.Straining,
                    Flow = GasCanister.ToLevel(entry.FlowMolesPerSecond),
                    Gas = entry.Gas,
                };
                if (!_syncedPipeFaults.TryGetValue(key, out PipeFault sent) || sent.Stage != fault.Stage || sent.Flow != fault.Flow
                    || sent.Gas != fault.Gas)
                {
                    _syncedPipeFaults[key] = fault;
                }

                if (!entry.Ruptured)
                    CreakPipe(key, entry);
            }

            foreach (Vector3Int key in _pipeFaultsGone)
            {
                _syncedPipeFaults.Remove(key);
                _pipeCreaks.Remove(key);
            }

            if (_pipeFaults.PendingBursts.Count == 0)
                return;

            PipeFaults.Entry[] bursts = new PipeFaults.Entry[_pipeFaults.PendingBursts.Count];
            for (int i = 0; i < bursts.Length; i++)
                bursts[i] = _pipeFaults.PendingBursts[i];

            _pipeFaults.ClearPendingBursts();
            foreach (PipeFaults.Entry burst in bursts)
            {
                PlayPipeSound(burst.Key.Coord, CanisterAudioTrackIds.Burst, PipeBurstVolume, PipeBurstMinRange, PipeBurstMaxRange);
                PipeRuptured?.Invoke(burst.Key.Coord, burst.Key.Layer);
            }
        }

        // As a straining canister sounds: pops that quicken, over a slow groan.
        private void CreakPipe(Vector3Int key, PipeFaults.Entry entry)
        {
            if (!_pipeCreaks.TryGetValue(key, out PipeCreak creak))
                _pipeCreaks[key] = creak = new PipeCreak();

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

            audio.PlayAudioSource(AudioType.Sfx, clip, new Vector3(coord.Grid.x, PipeSoundHeight, coord.Grid.y), null, false, volume,
                UnityEngine.Random.Range(0.92f, 1.08f), minRange, maxRange);
        }
    }
}
