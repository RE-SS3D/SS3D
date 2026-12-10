using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Inventory.Items;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// A container that comes packed, like the survival box: the server spawns <see cref="Items"/> into it each time its
    /// object is spawned. The container's save-contents switch is off, or a loaded station would pack it twice.
    /// </summary>
    public sealed class ContainerStartingContents : NetworkActor
    {
        [SerializeField]
        private AttachedContainer _container;

        [SerializeField]
        private List<ObjectAssetReference> _items = new();

        public AttachedContainer Container => _container;

        public IReadOnlyList<ObjectAssetReference> Items => _items;

        public override void OnStartServer()
        {
            base.OnStartServer();
            StartCoroutine(Fill());
        }

        private IEnumerator Fill()
        {
            // A frame later, once the object and its child container are both spawned.
            yield return null;
            // Only an empty container is packed, so nothing ever doubles what is already there.
            if (!_container.Empty || !SubSystems.TryGet(out ItemSubSystem items))
            {
                yield break;
            }

            foreach (ObjectAssetReference reference in _items)
            {
                items.SpawnItemInContainer(reference.Id, _container);
            }
        }
    }
}
