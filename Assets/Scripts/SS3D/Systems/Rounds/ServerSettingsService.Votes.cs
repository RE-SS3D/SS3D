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
        private readonly VotedMap _voted = new();

        /// <summary>Server: the map the players voted for that no round has started on yet; null without one.</summary>
        public string VotedPick => _voted.Pick;

        /// <summary>Server: the next round plays <paramref name="map"/>, in any round state; the running one keeps its own.</summary>
        public bool ServerSetVotedMap(string map)
        {
            if (this.RefuseOnClient()) return false;
            if (!SubSystems.Get<PersistenceSubSystem>().ListStationTemplates().Contains(map)) return false;

            if (map != _settings.Map)
            {
                _voted.Choose(map, _settings.Map);
                SetMap(map);
            }
            else
            {
                _voted.Keep(map);
            }

            return true;
        }

        /// <summary>Server: a round started on <paramref name="map"/>, so if the players voted for it their pick has had its try.</summary>
        public void RoundStartedOn(string map)
        {
            if (this.RefuseOnClient()) return;
            _voted.Started(map);
        }

        /// <summary>
        /// Server: no round could start on <paramref name="failed"/>. If the players voted for it, the map before it is back. True
        /// when the next start is on another map, so the server can carry on: nobody may be there to pick one.
        /// </summary>
        public bool DropVotedMap(string failed)
        {
            if (this.RefuseOnClient()) return false;
            if (_voted.TryDrop(failed, out string before))
            {
                Log.Warning(this, "The voted map {map} can't start a round; back to {previous}", Logs.ServerOnly, failed, before);
                SetMap(before);
            }

            return _settings.Map != failed;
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
