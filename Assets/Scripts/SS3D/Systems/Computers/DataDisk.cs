using System;
using UnityEngine;

namespace SS3D.Systems.Computers
{
    /// <summary>
    /// A data disk (pda.md §3; /tg/ <c>/obj/item/disk/computer</c>): carries apps from one device to another, without a network
    /// or an access check. Only the server knows what is on it.
    /// </summary>
    public sealed class DataDisk : MonoBehaviour
    {
        public const int PlainCapacity = 16;

        [SerializeField, Min(1)]
        [Tooltip("Room for apps: 16 on a plain disk, 32 on a head's.")]
        private int _capacity = PlainCapacity;

        [SerializeField]
        [Tooltip("What is on it from the start.")]
        private ComputerAppDefinition[] _apps = Array.Empty<ComputerAppDefinition>();

        private ComputerStorage _storage;

        public ComputerStorage Storage => _storage ??= Fill();

        private ComputerStorage Fill()
        {
            ComputerStorage storage = new(ComputerKinds.Pda | ComputerKinds.Computer, _capacity);
            foreach (ComputerAppDefinition app in _apps)
            {
                storage.Install(app);
            }

            return storage;
        }
    }
}
