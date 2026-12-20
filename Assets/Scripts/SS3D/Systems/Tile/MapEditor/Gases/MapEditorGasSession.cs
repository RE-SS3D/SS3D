using System;
using SS3D.Core;
using SS3D.Core.Behaviours;

namespace SS3D.Systems.Tile.MapEditor.Gases
{
    /// <summary>
    /// The map editor's clouds of gas for one session, what they ask the editor, and the puffs they are drawn with
    /// (creative-mode.md §2, Substances › Gases). <see cref="MapEditorSubstances.Bind"/> registers it in <see cref="SubSystems"/>
    /// while the editor exists, on every peer, and <see cref="MapEditorSubstances.Unbind"/> disposes it. <see cref="MapEditorGases"/>
    /// reads it from there, so nothing about the clouds outlives the session (SS3D0013).
    /// </summary>
    public sealed class MapEditorGasSession : ISubSystem, IDisposable
    {
        private readonly Func<bool> _isShowingReleased;
        private readonly Func<bool> _isAnyoneEditing;

        /// <param name="isShowingReleased">Whether this client has the editor open on the Gases tab.</param>
        /// <param name="isAnyoneEditing">Server: whether anybody has the editor open.</param>
        public MapEditorGasSession(IMapEditorGases gases, Func<bool> isShowingReleased, Func<bool> isAnyoneEditing)
        {
            Gases = gases;
            _isShowingReleased = isShowingReleased;
            _isAnyoneEditing = isAnyoneEditing;
        }

        public IMapEditorGases Gases { get; }

        /// <summary>Whether this client has the map editor open on the Gases tab, where clouds that were let go are drawn too.</summary>
        public bool IsShowingReleased => _isShowingReleased?.Invoke() == true;

        /// <summary>Server: whether anybody has the map editor open, so a loaded map's clouds float.</summary>
        public bool IsAnyoneEditing => _isAnyoneEditing?.Invoke() == true;

        /// <summary>The puffs every cloud and the placing ghost are drawn with.</summary>
        internal MapEditorGasCloudShape Shape { get; } = new();

        /// <summary>The clouds stop listening and go, and so does the puffs' material.</summary>
        public void Dispose()
        {
            (Gases as IDisposable)?.Dispose();
            Shape.Dispose();
        }
    }
}
