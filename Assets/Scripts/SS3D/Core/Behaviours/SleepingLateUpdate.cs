using System;
using UnityEngine;

namespace SS3D.Core.Behaviours
{
    /// <summary>
    /// A <see cref="SleepingStep"/> in LateUpdate, for what follows something else that moved this frame.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class SleepingLateUpdate : SleepingStep
    {
        /// <summary>Adds one to <paramref name="owner"/>, awake. <paramref name="step"/> returns whether it has more to do.</summary>
        public static SleepingLateUpdate On(GameObject owner, Func<bool> step) => Add<SleepingLateUpdate>(owner, step);

        private void LateUpdate() => Step();
    }
}
