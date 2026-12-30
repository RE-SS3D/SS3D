using System;
using UnityEngine;

namespace SS3D.Core.Behaviours
{
    /// <summary>
    /// Per-frame work that is only sometimes needed: <see cref="Wake"/> starts it, and it stops by itself once the step returns
    /// false. Unity calls nothing on it in between, so a station's hundreds of fixtures cost nothing at rest. Pick when it runs:
    /// <see cref="SleepingUpdate"/>, <see cref="SleepingLateUpdate"/> or <see cref="SleepingFixedUpdate"/>.
    /// <para>
    /// A component that nothing looks up can turn its own <c>enabled</c> off instead. An interaction target can't: one that is
    /// disabled offers nothing to click (<c>InteractionDiscovery</c>).
    /// </para>
    /// </summary>
    public abstract class SleepingStep : MonoBehaviour
    {
        private Func<bool> _step;

        /// <summary>Runs the step every frame from the next one on, until it says it is done.</summary>
        public void Wake()
        {
            // A synced value can still change while its object is being destroyed.
            if (this != null)
            {
                enabled = true;
            }
        }

        protected static T Add<T>(GameObject owner, Func<bool> step)
            where T : SleepingStep
        {
            T added = owner.AddComponent<T>();
            added._step = step;
            return added;
        }

        protected void Step()
        {
            if (_step == null || !_step())
            {
                enabled = false;
            }
        }
    }
}
