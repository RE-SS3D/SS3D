using System;

namespace SS3D.Systems.Tile
{
    /// <summary>While one is open, placing on wreckage leaves it (<see cref="TileSubSystem.KeepWreckage"/>).</summary>
    public readonly struct KeepWreckageScope : IDisposable
    {
        private readonly TileSubSystem _owner;

        public KeepWreckageScope(TileSubSystem owner)
        {
            _owner = owner;
            if (_owner != null)
                _owner.KeepWreckageDepth++;
        }

        public void Dispose()
        {
            if (_owner != null)
                _owner.KeepWreckageDepth--;
        }
    }
}
