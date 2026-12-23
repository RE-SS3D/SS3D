using System.Collections.Generic;
using SS3D.Attributes;
using UnityEngine;

namespace SS3D.Rendering.URP
{
    /// <summary>On every particle system that burns: <see cref="FlameRendererFeature"/> runs only while one exists.</summary>
    [DisallowMultipleComponent]
    internal sealed class FlameSource : MonoBehaviour
    {
        [SessionScoped]
        private static readonly HashSet<FlameSource> Alive = new();

        public static bool Any => Alive.Count > 0;

        private void OnEnable() => Alive.Add(this);

        private void OnDisable() => Alive.Remove(this);

        /// <summary>Each source takes itself off; this drops only one that Unity destroyed without telling it.</summary>
        [SessionReset(StateScope.Session)]
        private static int ResetStatics() => Alive.RemoveWhere(source => source == null);
    }
}
