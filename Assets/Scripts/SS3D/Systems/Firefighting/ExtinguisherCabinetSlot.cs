using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Firefighting
{
    /// <summary>What an <see cref="ExtinguisherCabinet"/> holds hangs in reach while its door is open, so a click on it takes it.</summary>
    public sealed class ExtinguisherCabinetSlot : MonoBehaviour, IOpenStorage
    {
        [SerializeField]
        private ExtinguisherCabinet _cabinet;

        public bool ItemsInReach => _cabinet != null && _cabinet.IsOpen;
    }
}
