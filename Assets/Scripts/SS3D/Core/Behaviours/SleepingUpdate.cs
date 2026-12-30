using System;
using UnityEngine;

namespace SS3D.Core.Behaviours
{
    /// <summary>
    /// A <see cref="SleepingStep"/> in Update.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class SleepingUpdate : SleepingStep
    {
        /// <summary>Adds one to <paramref name="owner"/>, awake. <paramref name="step"/> returns whether it has more to do.</summary>
        public static SleepingUpdate On(GameObject owner, Func<bool> step) => Add<SleepingUpdate>(owner, step);

        private void Update() => Step();
    }
}
