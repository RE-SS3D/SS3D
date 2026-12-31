namespace SS3D.Systems.Evacuation
{
    /// <summary>
    /// The dead man's switch (<c>round-end.md</c> §3): the shuttle is called once the station's last communications console is
    /// gone. A station that never had one is left alone. Pure C#.
    /// </summary>
    public sealed class EvacConsoleWatch
    {
        /// <summary>There was a console, and its loss hasn't been answered.</summary>
        private bool _armed;

        /// <summary>
        /// Told now and then how many <paramref name="consoles"/> stand; true once when the last is gone and nothing is under
        /// way. A shuttle flying back is waited for; one already coming or docked answers the loss.
        /// </summary>
        public bool IsDue(int consoles, EvacPhase phase)
        {
            if (consoles > 0)
            {
                _armed = true;
                return false;
            }

            if (!_armed || phase == EvacPhase.Returning)
                return false;

            _armed = false;
            return phase == EvacPhase.Idle;
        }

        /// <summary>Another round or another map: its consoles are still to be seen.</summary>
        public void Reset() => _armed = false;
    }
}
