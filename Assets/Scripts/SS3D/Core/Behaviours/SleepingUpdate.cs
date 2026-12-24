using System;
using UnityEngine;

namespace SS3D.Core.Behaviours
{
    /// <summary>
    /// Per-frame work that is only sometimes needed: <see cref="Wake"/> starts it, and it stops by itself once the step returns
    /// false. Unity calls no Update on it in between, so a station's hundreds of fixtures cost nothing at rest.
    /// <para>
    /// A component that nothing looks up can turn its own <c>enabled</c> off instead. An interaction target can't: one that is
    /// disabled offers nothing to click (<c>InteractionDiscovery</c>).
    /// </para>
    /// </summary>
    [AddComponentMenu("")]
    public sealed class SleepingUpdate : MonoBehaviour
    {
        private Func<bool> _step;

        /// <summary>Adds one to <paramref name="owner"/>, awake. <paramref name="step"/> returns whether it has more to do.</summary>
        public static SleepingUpdate On(GameObject owner, Func<bool> step)
        {
            SleepingUpdate update = owner.AddComponent<SleepingUpdate>();
            update._step = step;
            return update;
        }

        /// <summary>Runs the step every frame from the next Update on, until it says it is done.</summary>
        public void Wake()
        {
            // A synced value can still change while its object is being destroyed.
            if (this != null)
            {
                enabled = true;
            }
        }

        private void Update()
        {
            if (_step == null || !_step())
            {
                enabled = false;
            }
        }
    }
}
