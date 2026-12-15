using System.Collections.Generic;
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
            if (Active.Count == 0)
                return;

            float dt = Time.fixedDeltaTime;
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                LeakableLiquidContainer container = Active[i];
                if (container == null || !container.ServerStepLeak(dt))
                    Active.RemoveAt(i);
            }
        }

        private static void EnsureInstance()
        {
            if (Instance != null || !UnityEngine.Application.isPlaying)
                return;

            GameObject go = new(nameof(LiquidLeakRunner));
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<LiquidLeakRunner>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Active.Clear();
            Instance = null;
        }
    }
}
