using UnityEngine;

namespace SS3D.Systems.Botany
{
    public enum BotanyToolKind : byte
    {
        /// <summary>Clears weeds.</summary>
        Cultivator = 0,

        /// <summary>Digs a plant out.</summary>
        Spade = 1,

        /// <summary>Cuts a graft.</summary>
        Secateurs = 2,

        /// <summary>Cuts a trait gene out.</summary>
        GeneShears = 3,
    }

    /// <summary>What a held tool does at a tray (botany.md §3).</summary>
    public sealed class BotanyTool : MonoBehaviour
    {
        [SerializeField] private BotanyToolKind _kind;

        public BotanyToolKind Kind => _kind;
    }
}
