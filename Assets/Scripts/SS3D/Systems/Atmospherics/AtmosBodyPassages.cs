using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// Lets the bodies wind is carrying through empty frames and grilles (<see cref="WindPassage"/>), as
    /// <see cref="AtmosLooseBodies"/> does for items. A body feels wind only on the server (<see cref="Ragdoll.ServerApplyWind"/>,
    /// eased into <see cref="Ragdoll.WindFelt"/>), and the server's movement step wins, so this runs there every physics step.
    /// Kept out of <see cref="Ragdoll"/>, which sits at its class-size ratchet.
    /// </summary>
    internal sealed class AtmosBodyPassages
    {
        private readonly Dictionary<Ragdoll, WindPassage> _passing = new();
        private readonly List<Ragdoll> _stopped = new();

        /// <summary>Starts passing for bodies the wind now carries, and lets the others collide again once it has died away.</summary>
        public void Update()
        {
            foreach (Ragdoll body in Ragdoll.WindBodies)
            {
                if (body != null && !_passing.ContainsKey(body) && WindPassage.Carries(body.WindFelt, false))
                    _passing.Add(body, new WindPassage());
            }

            foreach (KeyValuePair<Ragdoll, WindPassage> passing in _passing)
            {
                Ragdoll body = passing.Key;
                if (body != null)
                    passing.Value.Update(body, body.WindSamplePosition, body.WindFelt);

                if (body == null || !passing.Value.IsPassing)
                    _stopped.Add(body);
            }

            foreach (Ragdoll body in _stopped)
                _passing.Remove(body);
            _stopped.Clear();
        }
    }
}
