using System.Collections.Generic;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Server: which living admins turned dead chat on, and for which body (observer.md §4). The choice belongs to
    /// the body: the moment an admin takes a different living body, dead chat is off again until they turn it on.
    /// Pure bookkeeping (EditMode-tested); <see cref="CommsSubSystem"/> decides who is playing what.
    /// </summary>
    public sealed class AdminDeadChat
    {
        private readonly Dictionary<string, object> _bodies = new();

        /// <summary>Has <paramref name="ckey"/> turned dead chat on while playing <paramref name="body"/>?</summary>
        public bool IsOn(string ckey, object body) =>
            !string.IsNullOrEmpty(ckey) && body != null && _bodies.TryGetValue(ckey, out object chosen) && ReferenceEquals(chosen, body);

        /// <summary>Turns it on for <paramref name="body"/>, or off if it was on for it. Returns whether it's now on.</summary>
        public bool Toggle(string ckey, object body)
        {
            if (IsOn(ckey, body))
            {
                _bodies.Remove(ckey);
                return false;
            }

            _bodies[ckey] = body;
            return true;
        }
    }
}
