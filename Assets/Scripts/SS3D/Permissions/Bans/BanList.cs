using System;
using System.Collections.Generic;
using System.Linq;

namespace SS3D.Permissions
{
    /// <summary>
    /// The server's bans in force, and the last address of each name seen since the server started (in memory only), so
    /// someone who just left can still be banned. Ended bans go, and their addresses with them: the log is the lasting record.
    /// </summary>
    public sealed class BanList
    {
        private readonly BanStore _store;
        private readonly Func<long> _now;
        private readonly List<Ban> _bans;
        private readonly Dictionary<string, string> _lastAddress = new();
        private int _nextId;

        /// <param name="now">Unix seconds.</param>
        public BanList(BanStore store, Func<long> now)
        {
            _store = store;
            _now = now;
            _bans = store.Load(out _nextId, out string problem);
            Problem = problem;
        }

        /// <summary>What was wrong with the file when it was read, for the admins; null when nothing was.</summary>
        public string Problem { get; }

        /// <summary>The bans in force, oldest first.</summary>
        public IReadOnlyList<Ban> InForce()
        {
            DropEnded();
            return _bans;
        }

        /// <summary>The ban that stops this login, or null.</summary>
        public Ban FindFor(string ckey, string address)
        {
            DropEnded();
            string key = BanRules.AddressKey(address);
            return _bans.FirstOrDefault(ban => BanRules.SameName(ban.ckey, ckey) || (key != null && ban.address == key));
        }

        /// <summary>Remembers where a name last logged in from.</summary>
        public void Remember(string ckey, string address) => _lastAddress[BanRules.NameKey(ckey)] = address;

        /// <summary>The address a new ban of <paramref name="ckey"/> keeps, or null (<see cref="BanRules.AddressToKeep"/>).</summary>
        /// <param name="connected">Each connected player's name and address.</param>
        public string AddressFor(string ckey, IReadOnlyCollection<KeyValuePair<string, string>> connected) =>
            BanRules.AddressToKeep(ckey, LastAddress(ckey, connected.FirstOrDefault(player => player.Key == ckey).Value), connected);

        /// <summary>
        /// Where a name last logged in from, or null. When that is unknown, as after a restart, or says nothing about who it is, it is
        /// what the ban the name has keeps: a new ban takes that one's place, and mustn't stop them less.
        /// </summary>
        /// <param name="here">Where this very name is connected from now, or null. Names that are alike share one memory, and it
        /// holds whoever of them came last: "Bob"'s address is not "bob_"'s.</param>
        public string LastAddress(string ckey, string here = null)
        {
            DropEnded();
            Ban ban = _bans.FirstOrDefault(old => old.HasAddress && BanRules.SameName(old.ckey, ckey));
            string address = here ?? _lastAddress.GetValueOrDefault(BanRules.NameKey(ckey));
            return address != null && (ban == null || BanRules.AddressKey(address) != null) ? address : ban?.address;
        }

        /// <summary>Bans a name, and the address if there is one, in place of any ban the name had.</summary>
        /// <param name="address">From <see cref="BanRules.AddressToKeep"/>.</param>
        /// <param name="lengthSeconds">0 is for good.</param>
        /// <param name="saveError">Why it couldn't be written, or null. The ban holds until the server stops either way.</param>
        public Ban Add(string ckey, string address, string reason, string admin, long lengthSeconds, int round, out string saveError)
        {
            long now = _now();
            Ban ban = new()
            {
                id = _nextId++,
                ckey = ckey,
                address = address ?? string.Empty,
                reason = BanRules.CleanReason(reason),
                admin = admin,
                bannedAt = now,
                expiresAt = lengthSeconds == 0 ? 0 : now + lengthSeconds,
                round = round,
            };
            _bans.RemoveAll(old => old.IsOver(now) || BanRules.SameName(old.ckey, ckey));
            _bans.Add(ban);
            _store.Save(_bans, _nextId, out saveError);
            return ban;
        }

        /// <summary>Lifts the ban of a name, or the one numbered <c>#12</c>; null when there is none.</summary>
        public Ban Lift(string nameOrNumber, out string saveError)
        {
            saveError = null;
            DropEnded();
            Ban ban = nameOrNumber.StartsWith("#", StringComparison.Ordinal) && int.TryParse(nameOrNumber.Substring(1), out int id)
                ? _bans.FirstOrDefault(b => b.id == id)
                : _bans.FirstOrDefault(b => BanRules.SameName(b.ckey, nameOrNumber));
            if (ban != null)
            {
                _bans.Remove(ban);
                _store.Save(_bans, _nextId, out saveError);
            }

            return ban;
        }

        private void DropEnded()
        {
            long now = _now();
            if (_bans.RemoveAll(ban => ban.IsOver(now)) > 0)
            {
                _store.Save(_bans, _nextId, out _);
            }
        }
    }
}
