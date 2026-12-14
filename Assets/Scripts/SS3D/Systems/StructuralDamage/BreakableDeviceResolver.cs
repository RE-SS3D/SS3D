using SS3D.Utils;
using System;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>Finds a working <see cref="BreakableDevice"/> along a shot or swing.</summary>
    public static class BreakableDeviceResolver
    {
        private static readonly Func<BreakableDevice, bool> Working = device => !device.IsBroken;

        /// <summary>
        /// The nearest working device whose collider <paramref name="ray"/> enters within
        /// <paramref name="maxDistance"/>. Wall mounts sit inside their wall's full-tile collider, so callers
        /// pass the wall hit plus <see cref="SS3D.Systems.Electricity.LightFixtureBulb.WallInset"/>.
        /// </summary>
        public static bool TryFind(Ray ray, float maxDistance, out BreakableDevice device, out RaycastHit hit) =>
            RayLookup<BreakableDevice>.TryFindNearest(ray, maxDistance, Working, out device, out hit);
    }
}
