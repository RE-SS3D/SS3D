using FishNet;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Rendering.URP;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Visualization
{
    /// <summary>
    /// Uploads authoritative atmos sim data to GPU textures after each tick.
    /// </summary>
    public sealed class AtmosVisualizationBridge : Actor
    {
        private AtmosSubSystem _atmos;
        private AtmosGpuUploader _uploader;

        protected override void OnStart()
        {
            _atmos = GetComponent<AtmosSubSystem>();
            _uploader = new AtmosGpuUploader(SubSystems.TryGet(out TileSubSystem tiles) ? tiles.Maps.Chart : null);
        }

        protected override void OnDestroyed()
        {
            AtmosRenderContext.ClearSnapshot();
            _uploader?.Dispose();
            _uploader = null;
        }

        /// <summary>Called by <see cref="AtmosSubSystem"/> after each simulation tick.</summary>
        public void PublishSnapshot()
        {
            // When synthetic debug source is active, keep its snapshot authoritative.
            if (AtmosRenderContext.IsDebugSnapshotOverrideEnabled())
                return;

            // Dedicated server has no local atmos VFX consumer.
            if (!InstanceFinder.IsClientStarted)
                return;

            if (_uploader == null || _atmos?.Simulation == null)
            {
                AtmosRenderContext.ClearSnapshot();
                return;
            }

            // Room air tints every floor of the station, so it asks for all of it (AtmosRenderContext.FullAtlasRequested).
            if (!AtmosRenderContext.FullAtlasRequested
                && TileAoiVisibility.TryGetLocalAoiTileBounds(out int minX, out int minZ, out int maxX, out int maxZ))
                _uploader.Refresh(_atmos.Simulation, minX, minZ, maxX, maxZ);
            else
                _uploader.Refresh(_atmos.Simulation);

            if (!_uploader.IsValid)
            {
                AtmosRenderContext.ClearSnapshot();
                return;
            }

            GasVisualProfileBuilder.GpuSet gasProfiles =
                GasVisualProfileBuilder.Build(_atmos.Reagents);
            AtmosRenderContext.SetSnapshot(_uploader.BuildSnapshot(gasProfiles));
        }
    }
}
