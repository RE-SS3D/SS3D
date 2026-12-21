using System;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;

namespace SS3D.Systems.Tile.MapEditor.Gases
{
    /// <summary>
    /// The map editor's clouds of gas for one session: the gases and the clouds this peer draws (creative-mode.md §2,
    /// Substances › Gases). <see cref="MapEditorSubstances.Bind"/> begins it while the editor exists, on every peer, and
    /// <see cref="MapEditorSubstances.Unbind"/> disposes it. <see cref="MapEditorGases"/> reads it from <see cref="SubSystems"/>,
    /// so nothing about the clouds is static (SS3D0013).
    /// </summary>
    /// <remarks>
    /// <see cref="SubSystems"/> only forgets what it holds, so the session's end disposes this one itself: the editor's hub
    /// goes with its scene and has done so by then, and one that is still here is a leak.
    /// </remarks>
    public sealed class MapEditorGasSession : ISubSystem, ISessionScoped, IDisposable
    {
        public MapEditorGasSession(IMapEditorGases gases, MapEditorGasCloudView clouds)
        {
            Gases = gases;
            Clouds = clouds;
        }

        public IMapEditorGases Gases { get; }

        /// <summary>The clouds as this peer knows and draws them.</summary>
        public MapEditorGasCloudView Clouds { get; }

        StateScope ISessionScoped.Scope => StateScope.Session;

        ResetExpect ISessionScoped.Expect => ResetExpect.Empty;

        int ISessionScoped.ResetScopedState()
        {
            Dispose();
            return 1;
        }

        /// <summary>From here the rest of the game finds it, and the session's end takes it.</summary>
        public void Begin()
        {
            SubSystems.Register(this);
            SessionScope.Register(this);
        }

        /// <summary>Nobody finds it any more, it stops listening, and its clouds go. Doing it twice does no harm.</summary>
        public void Dispose()
        {
            SubSystems.Unregister(this);
            SessionScope.Unregister(this);
            (Gases as IDisposable)?.Dispose();
            Clouds.Dispose();
        }
    }
}
