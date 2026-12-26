using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>What a <see cref="JanicartUpgrade"/> makes a janicart do.</summary>
    public enum JanicartUpgradeKind : byte
    {
        /// <summary>/tg/ <c>janicart_upgrade/buffer</c>: it cleans the floor it goes over.</summary>
        Buffer = 0,

        /// <summary>/tg/ <c>janicart_upgrade/vacuum</c>: what lies on the floor goes in the bag on its hook.</summary>
        Vacuum = 1,
    }

    /// <summary>An item that goes under a <see cref="Janicart"/>, one at a time (/tg/ <c>obj/item/janicart_upgrade</c>).</summary>
    public sealed class JanicartUpgrade : MonoBehaviour
    {
        [SerializeField]
        private JanicartUpgradeKind _kind;

        public JanicartUpgradeKind Kind => _kind;
    }
}
