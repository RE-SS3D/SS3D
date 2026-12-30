using System;
using UnityEngine;

namespace SS3D.Core.Behaviours
{
    /// <summary>
    /// A <see cref="SleepingStep"/> in FixedUpdate, for what pushes a rigidbody.
    /// </summary>
    [AddComponentMenu("")]
    public sealed class SleepingFixedUpdate : SleepingStep
    {
        /// <summary>Adds one to <paramref name="owner"/>, awake. <paramref name="step"/> returns whether it has more to do.</summary>
        public static SleepingFixedUpdate On(GameObject owner, Func<bool> step) => Add<SleepingFixedUpdate>(owner, step);

        private void FixedUpdate() => Step();
    }
}
