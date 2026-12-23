#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;

namespace SS3D.Systems.Entities
{
    /// <summary>
    /// A player's character, apart from the body it is in: it moves from a person to a ghost, a creature or another person
    /// (<see cref="MindSubSystem.ServerMove"/>) and keeps its name.
    /// </summary>
    public class Mind : NetworkActor
    {
        public readonly SyncVar<Player> player = new();

        /// <summary>In-character name from the player's lobby character; empty if none was sent.</summary>
        public readonly SyncVar<string> CharacterName = new();

        /// <summary>Server: the body this mind is in, null between two. Only <see cref="MindSubSystem"/> writes it.</summary>
        public Entity Body { get; private set; }

        protected override void OnAwake()
        {
            base.OnAwake();
            player.OnChange += SyncPlayer;
        }

        /// <summary>The name shown in-world: the character name, else the ckey.</summary>
        public string DisplayName => !string.IsNullOrEmpty(CharacterName.Value) ? CharacterName.Value : player.Value?.Ckey;

        internal void ServerSetPlayer(Player newPlayer)
        {
            if (this.RefuseOnClient()) return;
            player.Value = newPlayer;
        }

        internal void ServerSetBody(Entity body) => Body = body;

        public void SyncPlayer(Player oldPlayer, Player newPlayer, bool asServer)
        {
            // FishNet 4 reads a Player this client hasn't spawned (yet) as null.
            if ((!IsServerInitialized && IsHostInitialized) || newPlayer == null)
            {
                return;
            }

            name = $"Mind - {newPlayer.Ckey}";
        }
    }
}
