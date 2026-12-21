#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using SS3D.Attributes;
using UnityEngine;

namespace SS3D.Core
{
    /// <summary>
    /// Server: a ref-counted note that the station is mid-way through a batch of tile changes spread over frames, such as
    /// a big blast's wreckage coming off the map a slice a frame. Systems that rebuild a derived graph from the tiles
    /// (electricity) wait for the batch to close and rebuild once, instead of after every slice. Unlike
    /// <see cref="WorldSimSuspension"/>, nothing pauses: atmos still sees each breach open as it happens.
    /// </summary>
    public static class TileMutationBatch
    {
        private static int Depth;

        /// <summary>True while at least one <see cref="Scope"/> is open.</summary>
        public static bool IsOpen => Depth > 0;

        /// <summary>Opens a scope; dispose it when the batch is done. Disposing twice is harmless.</summary>
        public static Scope Begin(string reason)
        {
            Depth++;
            return new Scope(reason);
        }

        public sealed class Scope : IDisposable
        {
            private bool _disposed;

            internal Scope(string reason) => Reason = reason;

            /// <summary>What opened the batch ("blast demolition"), for logs.</summary>
            public string Reason { get; }

            public void Dispose()
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                Depth = Math.Max(0, Depth - 1);
            }
        }

        /// <summary>Enter Play Mode without a domain reload must not inherit a scope a previous session leaked.</summary>
        [SessionReset(StateScope.Session)]
        private static int ResetForNewSession()
        {
            int found = Depth;
            Depth = 0;
            return found;
        }
    }
}
