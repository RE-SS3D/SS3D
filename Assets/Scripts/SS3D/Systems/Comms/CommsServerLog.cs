using System;
using System.IO;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Entities;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Server: the chat record of a session. Each line goes to <c>Logs/Comms.txt</c> prefixed with UTC time and round
    /// id, with speakers as "Character/ckey", and is mirrored into the structured log so chat lines up with
    /// LogServer.json. Players never see either. Before 2026-12-05 Comms.txt had no time, round or ckey and left
    /// local speech out, so playtest chat could not be placed.
    /// </summary>
    public sealed class CommsServerLog
    {
        private readonly string _path = $"{UnityEngine.Application.dataPath}/../Logs/Comms.txt";

        /// <summary>
        /// Records a feed line. <paramref name="speaker"/> is the player behind it, as "Character/ckey": the message only has
        /// the name others see, which a disguise changes. Null for a line from the station itself.
        /// </summary>
        public void Append(CommsMessage message, string speaker)
        {
            string sender = string.IsNullOrEmpty(speaker) ? message.Sender : speaker;
            Append($"[{message.Kind}] [{message.ChannelId}] [{sender}] {message.Text}");
        }

        public void Append(string line)
        {
            int round = SubSystems.TryGet(out Rounds.RoundSubSystem rounds) ? rounds.RoundId : 0;
            Log.Information(this, "Chat R{roundId} {chatLine}", Logs.ServerOnly, round, line);
            try
            {
                using StreamWriter writer = new StreamWriter(_path, true);
                writer.WriteLine($"{DateTime.UtcNow:yyyy-MM-ddTHH:mm:ssZ} R{round} {line}");
            }
            catch (Exception e)
            {
                Log.Information(this, "Error writing comms log: {error}", Logs.ServerOnly, e.Message);
            }
        }

        /// <summary>Character name and ckey, e.g. "Mantra Crina/Mantra".</summary>
        public static string SpeakerLabel(LocalSpeechEmitter emitter)
        {
            Entity entity = emitter.GetComponent<Entity>();
            Mind mind = entity != null ? entity.Mind : null;
            if (mind == null)
            {
                return emitter.name;
            }

            Player player = mind.player.Value;
            return player != null ? $"{mind.DisplayName}/{player.Ckey}" : mind.DisplayName;
        }
    }
}
