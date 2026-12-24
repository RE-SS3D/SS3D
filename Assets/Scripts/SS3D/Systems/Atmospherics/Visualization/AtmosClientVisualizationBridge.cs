using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Rendering.URP;
using SS3D.Systems.Tile;

namespace SS3D.Systems.Atmospherics.Visualization
{
    /// <summary>
    /// Pure-client counterpart to <see cref="AtmosVisualizationBridge"/>. Has no
    /// <see cref="AtmosSimulation"/> of its own; instead it builds its atlas from
    /// <see cref="AtmosChunkPatch"/> data pushed by the server (see
    /// <see cref="AtmosSubSystem"/>'s dirty-chunk broadcast).
    /// </summary>
    public sealed class AtmosClientVisualizationBridge : Actor
    {
        private AtmosSubSystem _atmos;
        private AtmosClientAtlas _atlas;

        protected override void OnStart()
        {
            _atmos = GetComponent<AtmosSubSystem>();
            _atlas = new AtmosClientAtlas(SubSystems.TryGet(out TileSubSystem tiles) ? tiles.Maps.Chart : null);
        }

        protected override void OnDestroyed()
        {
            AtmosRenderContext.ClearSnapshot();
            _atlas?.Dispose();
            _atlas = null;
        }

        public void ApplyChunkPatch(AtmosChunkPatch patch)
        {
            if (AtmosRenderContext.IsDebugSnapshotOverrideEnabled() || _atlas == null)
                return;

            _atlas.ApplyChunkPatch(patch);
            Publish();
        }

        private void Update()
        {
            if (_atlas != null && !AtmosRenderContext.IsDebugSnapshotOverrideEnabled() && _atlas.TryFollowChart())
                Publish();
        }

        private void Publish()
        {
            if (!_atlas.IsValid)
                return;

            GasVisualProfileBuilder.GpuSet gasProfiles =
                GasVisualProfileBuilder.Build(_atmos != null ? _atmos.Reagents : null);
            AtmosRenderContext.SetSnapshot(_atlas.BuildSnapshot(gasProfiles));
        }
    }
}
