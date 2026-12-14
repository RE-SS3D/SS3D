using FishNet;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Who said a dead chat line: the character it is signed with, and the ghost a bubble floats over (comms.md §7).
    /// </summary>
    public static class DeadChatSpeaker
    {
        /// <summary>The character name on the mind of whatever the connection controls (a body or a ghost); empty if none.</summary>
        public static string CharacterOf(NetworkConnection conn)
        {
            foreach (NetworkObject nob in conn.Objects)
            {
                if (nob != null && nob.TryGetComponent(out Entity entity) && entity.Mind != null
                    && !string.IsNullOrEmpty(entity.Mind.CharacterName.Value))
                {
                    return entity.Mind.CharacterName.Value;
                }
            }

            return string.Empty;
        }

        /// <summary>The object id of the connection's ghost, or -1 if it has none (an observer).</summary>
        public static int GhostObjectIdOf(NetworkConnection conn)
        {
            foreach (NetworkObject nob in conn.Objects)
            {
                if (nob != null && nob.TryGetComponent(out HumanoidGhostController _))
                {
                    return nob.ObjectId;
                }
            }

            return -1;
        }

        /// <summary>
        /// The ghost a received dead chat line came from, if this client sees it. Only dead chat readers get the line, and only
        /// ghosts see ghosts, so a living admin reading dead chat resolves nothing.
        /// </summary>
        public static bool TryResolveGhost(OocChatMessage message, out Entity ghost)
        {
            ghost = null;
            return message.Channel == OocChannel.Dead && !message.Replay && message.SpeakerObjectId >= 0
                && !string.IsNullOrEmpty(message.Text) && InstanceFinder.IsClientStarted
                && InstanceFinder.ClientManager.Objects.Spawned.TryGetValue(message.SpeakerObjectId, out NetworkObject nob)
                && nob != null && nob.TryGetComponent(out ghost);
        }
    }
}
