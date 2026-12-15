using SS3D.Core;
using SS3D.Data.Persistence;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.GasMarkers;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Persistence
{
    public sealed class GasMarkerPersistenceContributor : IPersistenceContributor
    {
        public const string ContributorIdValue = "gas-markers";

        private readonly Func<TileSubSystem> _tileSubSystemProvider;

        public GasMarkerPersistenceContributor(Func<TileSubSystem> tileSubSystemProvider)
        {
            _tileSubSystemProvider = tileSubSystemProvider;
        }

        public string ContributorId => ContributorIdValue;

        public PersistenceLayer Layer => PersistenceLayer.StationTemplate;

        public int LoadOrder => 115;

        public object DeserializePayload(string payloadJson) => JsonUtility.FromJson<SavedGasMarkerChunkPayload>(payloadJson);

        public object Capture() => new SavedGasMarkerChunkPayload
        {
            records = _tileSubSystemProvider()?.GasMarkers?.Records.ToArray() ?? Array.Empty<GasMarkerRecord>(),
            gasIds = CurrentGasIds()?.ToArray(),
        };

        public void Restore(object data, PersistenceContext context)
        {
            if (data is not SavedGasMarkerChunkPayload payload)
                return;

            GasMarkerRecord[] records = payload.RecordsFor(CurrentGasIds(), out int dropped);
            if (dropped > 0)
                Debug.LogWarning($"Gas markers: {dropped} gas shares name a gas the reagent registry no longer holds, and were dropped.");

            _tileSubSystemProvider()?.GasMarkers?.ReplaceAll(records);
        }

        /// <summary>The reagent id of each gas slot, by the station's registry (2026-12_matter-model.md: saves keep string ids).</summary>
        private static List<string> CurrentGasIds()
        {
            ReagentRegistry registry = SubSystems.TryGet(out AtmosSubSystem atmos) ? atmos.Reagents : null;
            return registry != null ? registry.Gases.Select(gas => gas.Id).ToList() : null;
        }
    }
}
