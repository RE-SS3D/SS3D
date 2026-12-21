#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>A piece whose integrity look is put on by <see cref="IntegrityPresentationQueue"/>.</summary>
    public interface IQueuedIntegrityPresentation
    {
        /// <summary>Set while it waits in the queue, so a piece hit many times in one frame waits once.</summary>
        bool PresentationQueued { get; set; }

        /// <summary>Puts on the look of its integrity as it stands now.</summary>
        void PresentQueuedIntegrity();
    }

    /// <summary>
    /// Integrity looks (<see cref="StructuralIntegrityPresenter"/>) put on a few at a time in Play Mode, from
    /// <c>TileSubSystem.LateUpdate</c>: a big blast changes thousands of pieces in one frame, and dressing each one's
    /// overlay there cost ~50 ms. A piece shows its stage as it stands when its turn comes. Outside Play Mode the look
    /// goes on at once.
    /// </summary>
    public static class IntegrityPresentationQueue
    {
        /// <summary>Time a frame spends putting looks on.</summary>
        public const double BudgetMs = 1d;

        /// <summary>Looks put on each frame however long they take, so the queue always moves.</summary>
        private const int MinPerFrame = 4;

        private static readonly Queue<IQueuedIntegrityPresentation> Pending = new();

        public static int Count => Pending.Count;

        /// <summary>Queues <paramref name="piece"/>; false outside Play Mode, where the caller puts the look on itself.</summary>
        public static bool TryEnqueue(IQueuedIntegrityPresentation piece)
        {
            if (!UnityEngine.Application.isPlaying)
                return false;

            if (!piece.PresentationQueued)
            {
                piece.PresentationQueued = true;
                Pending.Enqueue(piece);
            }

            return true;
        }

        /// <summary>Puts looks on until <see cref="BudgetMs"/> is spent.</summary>
        public static void Drain()
        {
            if (Pending.Count == 0)
                return;

            long deadline = Stopwatch.GetTimestamp() + (long)(BudgetMs * Stopwatch.Frequency / 1000d);
            int applied = 0;
            while (Pending.Count > 0 && (applied < MinPerFrame || Stopwatch.GetTimestamp() < deadline))
            {
                IQueuedIntegrityPresentation piece = Pending.Dequeue();
                if (piece is Object unityObject && !unityObject)
                    continue;

                piece.PresentationQueued = false;
                piece.PresentQueuedIntegrity();
                applied++;
            }
        }
    }
}
