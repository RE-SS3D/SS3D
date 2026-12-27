using System;
using System.Collections.Generic;
using System.Linq;

namespace SS3D.Systems.WorldReadiness
{
    /// <summary>
    /// The listeners of a <c>WhenReady</c> that thousands wait on. Each is let go as it is called: it has
    /// nothing left to wait for. In a plain event every arrival and departure copies the whole list, which took most
    /// of a second of the load on a station of 54,000 objects.
    /// </summary>
    public sealed class ReadyListeners
    {
        private readonly HashSet<Action> _waiting = new();

        public void Add(Action listener) => _waiting.Add(listener);

        public void Remove(Action listener) => _waiting.Remove(listener);

        public void CallAndLetGo()
        {
            Action[] called = _waiting.ToArray();
            _waiting.Clear();
            foreach (Action listener in called)
                listener();
        }
    }
}
