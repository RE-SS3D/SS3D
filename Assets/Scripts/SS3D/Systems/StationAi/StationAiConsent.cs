using System;
using System.Collections.Generic;
using FishNet.Broadcast;

namespace SS3D.Systems.StationAi
{
    /// <summary>Client to server: whether what this player says and writes may go to the service behind the station AI.</summary>
    [Serializable]
    public struct StationAiConsentMessage : IBroadcast
    {
        /// <summary>The service they answered for (<c>ServerSettingsService.ChatService</c>); an answer for another one doesn't count.</summary>
        public string Service;
        public bool Allows;
    }

    /// <summary>
    /// Server: whose words may go to the outside service (ai-cyborgs.md §9). Nobody's do until they said yes. A no counts at
    /// once. A yes after a no waits for the next round, so that nobody plots unheard and then asks the AI for a door.
    /// </summary>
    public sealed class StationAiConsent
    {
        private readonly Dictionary<string, bool> _allows = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _fromNextRound = new(StringComparer.OrdinalIgnoreCase);

        /// <param name="isRoundRunning">Whether a round with an AI is going on.</param>
        /// <returns>Whether their words went to it until now and no longer do.</returns>
        public bool Answer(string account, bool allows, bool isRoundRunning)
        {
            bool didAllow = MayHear(account);
            _fromNextRound.Remove(account);
            if (allows && isRoundRunning && _allows.TryGetValue(account, out bool before) && !before)
            {
                _fromNextRound.Add(account);
                return false;
            }

            _allows[account] = allows;
            return didAllow && !allows;
        }

        public bool MayHear(string account) => !string.IsNullOrEmpty(account) && _allows.TryGetValue(account, out bool allows) && allows;

        public void RoundEnded()
        {
            foreach (string account in _fromNextRound) _allows[account] = true;
            _fromNextRound.Clear();
        }

        public void Clear()
        {
            _allows.Clear();
            _fromNextRound.Clear();
        }
    }
}
