using System.Linq;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.Persistence;

namespace SS3D.Systems.Rounds
{
    /// <summary>The map the players voted for (round-config.md §7a). It is the Map setting, so an admin can still change it.</summary>
    public sealed partial class ServerSettingsService
    {
        private string _votedMap;
        private string _mapBeforeVote;

        /// <summary>Server: the next round plays <paramref name="map"/>, in any round state; the running one keeps its own.</summary>
        public bool ServerSetVotedMap(string map)
        {
            if (this.RefuseOnClient()) return false;
            if (!SubSystems.Get<PersistenceSubSystem>().ListStationTemplates().Contains(map)) return false;

            if (map != _settings.Map)
            {
                _mapBeforeVote = _settings.Map;
                _votedMap = map;
                SetMap(map);
            }

            return true;
        }

        /// <summary>
        /// Server: the round couldn't start. When that was on a voted map, puts back the one before it and returns true, so the
        /// server carries on: nobody may be there to pick another.
        /// </summary>
        public bool DropVotedMap()
        {
            if (this.RefuseOnClient()) return false;
            if (_votedMap == null || _votedMap != _settings.Map) return false;

            Log.Warning(this, "The voted map {map} can't start a round; back to {previous}", Logs.ServerOnly, _votedMap, _mapBeforeVote);
            _votedMap = null;
            SetMap(_mapBeforeVote);
            return true;
        }

        private void SetMap(string map)
        {
            if (this.RefuseOnClient()) return;
            ServerSettings previous = _settings;
            _settings.Map = map;
            _pushPending = true;
            ServerChanged?.Invoke(previous, _settings);
        }
    }
}
