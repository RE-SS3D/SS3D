#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Server-side ticker that steps ONLY actively leaking or open-tap <see cref="LeakableLiquidContainer"/> instances.
    /// Intact and empty tanks unregister themselves and incur zero per-frame processing cost.
    /// </summary>
    internal sealed class LiquidLeakRunner : MonoBehaviour
    {
        private static readonly List<LeakableLiquidContainer> Active = new();
        private static LiquidLeakRunner Instance;

        public static void Register(LeakableLiquidContainer container)
        {
            if (container == null || Active.Contains(container))
                return;

            Active.Add(container);
            EnsureInstance();
        }

        public static void Unregister(LeakableLiquidContainer container)
        {
            Active.Remove(container);
        }

        private void FixedUpdate()
        {
            StepActive(Time.fixedDeltaTime);
        }

        internal static void StepActive(float dt)
        {
            if (Active.Count == 0)
                return;

            LeakableLiquidContainer[] snapshot = Active.ToArray();
            for (int i = snapshot.Length - 1; i >= 0; i--)
            {
                LeakableLiquidContainer container = snapshot[i];
                if (!Active.Contains(container))
                    continue;

                if (container == null || !container.ServerStepLeak(dt))
                    Unregister(container);
            }
        }

        private static void EnsureInstance()
        {
            if (Instance != null || !UnityEngine.Application.isPlaying)
                return;

            GameObject go = new(nameof(LiquidLeakRunner));
            SessionScope.KeepAcrossScenes(go, typeof(LiquidLeakRunner));
            Instance = go.AddComponent<LiquidLeakRunner>();
        }

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            Active.Clear();
            Instance = null;
            return 0;
        }
    }
}
