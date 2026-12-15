using SS3D.Rendering.URP;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

namespace EditorTests.Atmospherics
{
    internal readonly struct ReactAtmosJobResult
    {
        internal readonly float PlasmaBurned;
        internal readonly float OxygenConsumed;
        internal readonly float CarbonDioxideProduced;
        internal readonly float BurnIntensity;
        internal readonly float TotalMolesBefore;
        internal readonly float TotalMolesAfter;
        internal readonly float TemperatureAfter;

        internal ReactAtmosJobResult(
            float plasmaBurned,
            float oxygenConsumed,
            float carbonDioxideProduced,
            float burnIntensity,
            float totalMolesBefore,
            float totalMolesAfter,
            float temperatureAfter)
        {
            PlasmaBurned = plasmaBurned;
            OxygenConsumed = oxygenConsumed;
            CarbonDioxideProduced = carbonDioxideProduced;
            BurnIntensity = burnIntensity;
            TotalMolesBefore = totalMolesBefore;
            TotalMolesAfter = totalMolesAfter;
            TemperatureAfter = temperatureAfter;
        }
    }

    internal static class AtmosTestFixtures
    {
        internal static AtmosSimulation CreateSealedRoomSimulation(
            TileMapTestUtilities.MapContext context,
            int size,
            out int mapId)
        {
            return CreateSealedRoomSimulation(context, size, size, out mapId);
        }

        /// <summary>A sealed rectangular room at the map origin; every chunk it touches is simulated.</summary>
        internal static AtmosSimulation CreateSealedRoomSimulation(
            TileMapTestUtilities.MapContext context,
            int width,
            int depth,
            out int mapId)
        {
            const int origin = 0;
            TileMapTestUtilities.BuildWalledRoom(context, origin, origin, width, depth);

            mapId = context.Map.MapId;
            var simulation = new AtmosSimulation(context.Query, mapId, AtmosConstants.DefaultGasCount);
            int outerWidth = width + 2;
            int outerDepth = depth + 2;
            for (int chunkX = 0; chunkX * AtmosConstants.ChunkSize < outerWidth; chunkX++)
            {
                for (int chunkZ = 0; chunkZ * AtmosConstants.ChunkSize < outerDepth; chunkZ++)
                {
                    simulation.CreateChunk(new TileChunkRef
                    {
                        MapId = mapId,
                        ChunkKey = new Vector2Int(chunkX, chunkZ),
                        Origin = new Vector3(chunkX * AtmosConstants.ChunkSize, 0f, chunkZ * AtmosConstants.ChunkSize),
                    });
                }
            }

            for (int x = 0; x < outerWidth; x++)
            {
                for (int z = 0; z < outerDepth; z++)
                    simulation.UpdateCell(new TileCoord(mapId, origin + x, origin + z));
            }

            return simulation;
        }

        /// <summary>
        /// The simulation's cells bound to a fresh exchange ledger over the core reagent registry, as the server binds them
        /// (2026-12_matter-model.md, Decision 63): every write into the cells goes through it.
        /// </summary>
        internal static AtmosLedgerSite Ledgered(AtmosSimulation simulation)
        {
            ReagentRegistry registry = UnityEditor.AssetDatabase.LoadAssetAtPath<ReagentRegistry>(
                "Assets/Content/Systems/Substances/CoreReagentRegistry.asset");
            registry.Initialize();
            var ledger = new MatterLedger(registry.Count);
            var cells = new AtmosLedgerSite(simulation, AtmosGasTable.SpecificHeats(registry), AtmosLedgerSite.GasSlots(registry))
            {
                Ledger = ledger,
            };
            ledger.Bind(MatterSiteKind.Cell, cells);
            return cells;
        }

        internal static int InteriorOrigin => 1;

        internal static TileCoord InteriorCoord(int mapId, int interiorSize) =>
            new TileCoord(mapId, InteriorOrigin + (interiorSize - 1) / 2, InteriorOrigin + (interiorSize - 1) / 2);

        internal static void IgnitePlasmaFire(AtmosSimulation simulation, TileCoord coord, float plasmaMoles, float oxygenMoles)
        {
            simulation.DebugAddMoles(coord, AtmosConstants.Plasma, plasmaMoles);
            simulation.DebugAddMoles(coord, AtmosConstants.Oxygen, oxygenMoles);
            simulation.SetTemperature(coord, 1000f);
        }

        internal static float SumGas(AtmosSimulation simulation, int mapId, int interiorSize, GasId gasId)
        {
            float total = 0f;
            for (int x = 0; x < interiorSize; x++)
            {
                for (int z = 0; z < interiorSize; z++)
                {
                    total += simulation.GetMoles(
                        new TileCoord(mapId, InteriorOrigin + x, InteriorOrigin + z),
                        gasId);
                }
            }

            return total;
        }

        internal static ReactAtmosJobResult RunReactAtmosJobOnCell(
            float plasmaMoles,
            float oxygenMoles,
            float carbonDioxideMoles,
            float nitrogenMoles,
            float temperature,
            float deltaTime)
        {
            const int maxGasTypes = AtmosConstants.MaxGasTypes;
            const int gasTypeCount = AtmosConstants.DefaultGasCount;

            var moles = new NativeArray<float>(maxGasTypes, Allocator.Temp);
            var meta = new NativeArray<AtmosCellMeta>(1, Allocator.Temp);
            var burn = new NativeArray<float>(1, Allocator.Temp);
            var active = new NativeArray<int>(1, Allocator.Temp);
            var specificHeats = new NativeArray<float>(maxGasTypes, Allocator.Temp);

            try
            {
                foreach (GasDefault gas in GasDefaults.Core)
                    specificHeats[gas.Id] = gas.SpecificHeat;

                int oxygenId = AtmosConstants.Oxygen.Value;
                int nitrogenId = AtmosConstants.Nitrogen.Value;
                int carbonDioxideId = AtmosConstants.CarbonDioxide.Value;
                int plasmaId = AtmosConstants.Plasma.Value;

                moles[oxygenId] = oxygenMoles;
                moles[nitrogenId] = nitrogenMoles;
                moles[carbonDioxideId] = carbonDioxideMoles;
                moles[plasmaId] = plasmaMoles;

                meta[0] = new AtmosCellMeta
                {
                    Temperature = temperature,
                    Volume = AtmosConstants.CellVolume,
                    State = AtmosCellState.Active,
                };
                active[0] = 0;

                float totalBefore = oxygenMoles + nitrogenMoles + carbonDioxideMoles + plasmaMoles;

                var reactJob = new ReactAtmosJob
                {
                    MaxGasTypes = maxGasTypes,
                    GasTypeCount = gasTypeCount,
                    OxygenId = oxygenId,
                    PlasmaId = plasmaId,
                    CarbonDioxideId = carbonDioxideId,
                    DeltaTime = deltaTime,
                    ActiveCells = active,
                    SpecificHeat = specificHeats,
                    Moles = moles,
                    CellMeta = meta,
                    BurnIntensity = burn,
                };
                reactJob.Execute();

                float plasmaAfter = moles[plasmaId];
                float oxygenAfter = moles[oxygenId];
                float carbonDioxideAfter = moles[carbonDioxideId];
                float totalAfter = oxygenAfter + moles[nitrogenId] + carbonDioxideAfter + plasmaAfter;

                return new ReactAtmosJobResult(
                    plasmaMoles - plasmaAfter,
                    oxygenMoles - oxygenAfter,
                    carbonDioxideAfter - carbonDioxideMoles,
                    burn[0],
                    totalBefore,
                    totalAfter,
                    meta[0].Temperature);
            }
            finally
            {
                if (moles.IsCreated)
                    moles.Dispose();
                if (meta.IsCreated)
                    meta.Dispose();
                if (burn.IsCreated)
                    burn.Dispose();
                if (active.IsCreated)
                    active.Dispose();
                if (specificHeats.IsCreated)
                    specificHeats.Dispose();
            }
        }

        internal static float SampleSnapshotScalar(
            AtmosRenderContext.Snapshot snapshot,
            TileCoord coord,
            Texture2D texture)
        {
            int localX = coord.Grid.x - (int)snapshot.AtlasBounds.x;
            int localZ = coord.Grid.y - (int)snapshot.AtlasBounds.y;
            int atlasWidth = (int)snapshot.AtlasBounds.z;
            int index = localZ * atlasWidth + localX;
            return texture.GetPixelData<float>(0)[index];
        }
    }
}
