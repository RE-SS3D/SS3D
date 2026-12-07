using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Entities.Observing
{
    /// <summary>
    /// Server: whose body this was. Added when a player's body dies and their ghost takes the mind away, so the ghost
    /// jump list can still name the corpse (<c>observer.md</c> §3). Not networked.
    /// </summary>
    public sealed class CorpseOwner : MonoBehaviour
    {
        public Player Player { get; private set; }

        /// <summary>The character's name at death; the account when there was none.</summary>
        public string CharacterName { get; private set; }

        /// <summary>Server: marks <paramref name="body"/> as <paramref name="player"/>'s corpse.</summary>
        public static void Mark(GameObject body, Player player, string characterName)
        {
            if (body == null || player == null)
                return;

            if (!body.TryGetComponent(out CorpseOwner owner))
                owner = body.AddComponent<CorpseOwner>();

            owner.Player = player;
            owner.CharacterName = characterName;
        }

        private void OnEnable() => SceneRegistry<CorpseOwner>.Register(this);

        private void OnDisable() => SceneRegistry<CorpseOwner>.Unregister(this);
    }
}
