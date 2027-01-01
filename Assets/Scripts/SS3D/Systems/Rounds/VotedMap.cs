namespace SS3D.Systems.Rounds
{
    /// <summary>The map the players voted for, until it has had its try, and the one to go back to if no round can start on it.</summary>
    public sealed class VotedMap
    {
        private string _map;
        private string _before;

        /// <summary>The players picked <paramref name="map"/>, and the setting was <paramref name="current"/>.</summary>
        public void Choose(string map, string current)
        {
            // An earlier pick that never had its try is no map to go back to.
            if (_map == null || _map != current)
            {
                _before = current;
            }

            _map = map;
        }

        /// <summary>A round started on <paramref name="map"/>. If that is the voted one, it has had its try.</summary>
        public void Started(string map)
        {
            if (map == _map)
            {
                Forget();
            }
        }

        /// <summary>From here on the map is the admins' choice, even if it is the same one.</summary>
        public void Forget() => _map = null;

        /// <summary>
        /// No round could start on <paramref name="failed"/>. True, once, when that is the voted map: <paramref name="before"/> is
        /// the one to go back to. Another map's failure says nothing about the voted one, which keeps its try.
        /// </summary>
        public bool TryDrop(string failed, out string before)
        {
            before = _before;
            if (_map == null || failed != _map)
            {
                return false;
            }

            Forget();
            return true;
        }
    }
}
