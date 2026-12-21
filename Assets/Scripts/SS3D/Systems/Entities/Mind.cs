#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;

namespace SS3D.Systems.Entities
{
    /// <summary>
    /// Representation of a mind, it is what "owns" an entity (player controllable).
    /// A mind is controlled by a Player, a Player can control multiple minds (not at the same time).
    /// </summary>
    public class Mind : NetworkActor
    {
        public readonly SyncVar<Player> player = new();

        public readonly SyncVar<Entity> Entity = new();

        /// <summary>In-character name from the player's lobby character; empty if none was sent.</summary>
        public readonly SyncVar<string> CharacterName = new();

        protected override void OnAwake()
        {
            base.OnAwake();
            player.OnChange += SyncPlayer;
        }

        /// <summary>The name shown in-world: the character name, else the ckey.</summary>
        public string DisplayName => !string.IsNullOrEmpty(CharacterName.Value) ? CharacterName.Value : player.Value?.Ckey;

        public static Mind Empty { get; private set; }

        protected override void OnStart()
        {
            base.OnStart();

            Empty = SubSystems.Get<MindSubSystem>().EmptyMind;
        }

        public void SetPlayer(Player player)
        {
            if (this.RefuseOnClient()) return;
            this.player.Value = player;
        }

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