using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Inventory.Items;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// A container that comes packed, as a /tg/ closet's type fills it (<c>PopulateContents</c>): the server spawns
    /// <see cref="Items"/> into it each time its object is spawned.
    /// <para>
    /// A locker's is its <b>preset</b> (owner, 2027-01-01): the map editor shows it as a switch, on by default, and the
    /// saved map keeps the switch and only what the mapper added, so a changed preset reaches every map
    /// (<see cref="ContainerContentsSetup"/>). Where the contents don't save (the container's save-contents switch is off,
    /// like the survival box's) it is always packed and the editor doesn't list it.
    /// </para>
    /// </summary>
    public sealed class ContainerStartingContents : NetworkActor
    {
        /// <summary>Server: the units of each stored item that came with the preset; the rest of a stack was added to it.</summary>
        private readonly Dictionary<Item, int> _packed = new();

        [SerializeField]
        private AttachedContainer _container;

        [SerializeField]
        private List<ObjectAssetReference> _items = new();

        private bool _usesPreset = true;
        private bool _awaitsFirstPack;

        public AttachedContainer Container => _container;

        public IReadOnlyList<ObjectAssetReference> Items => _items;

        /// <summary>Server: whether the container comes with its preset; a mapper can switch it off, and a crew-built one has none.</summary>
        public bool UsesPreset => _usesPreset;

        /// <summary>How many of the preset's items the container had no room for when it was last packed.</summary>
        public int LeftOut { get; private set; }

        /// <summary>The preset of <paramref name="container"/>, or null. Not that of a locker it is stored in.</summary>
        public static ContainerStartingContents Of(AttachedContainer container)
        {
            if (container == null)
            {
                return null;
            }

            foreach (ContainerStartingContents preset in container.GetComponentsInParent<ContainerStartingContents>(true))
            {
                if (preset._container == container)
                {
                    return preset;
                }
            }

            return null;
        }

        /// <summary>Server: how many of <paramref name="item"/>'s units came with the preset of the container it is in; 0 for none.</summary>
        public static int PackedUnits(Item item)
        {
            ContainerStartingContents preset = item == null ? null : Of(item.Container);
            return preset != null && preset._packed.TryGetValue(item, out int units) ? Mathf.Min(units, UnitsOf(item)) : 0;
        }

        /// <summary>
        /// Server: leaves out the preset of something the crew just built, as /tg/'s built closets are empty: one made from
        /// two sheets of steel would otherwise hand out a free kit. Call it in the frame it was placed.
        /// </summary>
        public static void ServerLeaveOut(GameObject built)
        {
            if (built == null)
            {
                return;
            }

            foreach (ContainerStartingContents preset in built.GetComponentsInChildren<ContainerStartingContents>(true))
            {
                preset.ServerReset(false);
            }
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            ServerReset(true);
            _awaitsFirstPack = true;
            StartCoroutine(PackOnceSpawned());
        }

        /// <summary>Server: switches the preset without packing it, for a container about to be refilled (<see cref="ServerPack"/>).</summary>
        internal void ServerReset(bool usesPreset)
        {
            _usesPreset = usesPreset;
            _packed.Clear();
            LeftOut = 0;
        }

        /// <summary>
        /// Server: packs the preset beside what is already there, when it is on. Does nothing before the first frame, when
        /// it is packed anyway.
        /// </summary>
        internal void ServerPack()
        {
            if (!_usesPreset || _awaitsFirstPack || !SubSystems.TryGet(out ItemSubSystem items))
            {
                return;
            }

            Dictionary<Item, int> before = new();
            foreach (Item item in _container.Items)
            {
                if (item != null)
                {
                    before[item] = UnitsOf(item);
                }
            }

            LeftOut = 0;
            foreach (ObjectAssetReference reference in _items)
            {
                // Reference, not Unity, null: a stack that merged into another is destroyed but went in.
                if (items.SpawnItemInContainer(Assets.Get<GameObject>(reference), _container, logSpawn: false) is null)
                {
                    LeftOut++;
                }
            }

            // By what changed, as a preset's sheets may have gone onto a stack the mapper put there.
            _packed.Clear();
            foreach (Item item in _container.Items)
            {
                if (item == null)
                {
                    continue;
                }

                before.TryGetValue(item, out int had);
                if (UnitsOf(item) > had)
                {
                    _packed[item] = UnitsOf(item) - had;
                }
            }
        }

        private static int UnitsOf(Item item) => Mathf.Max(1, item.StackCount);

        private IEnumerator PackOnceSpawned()
        {
            // A frame later, once the object and its child container are both spawned.
            yield return null;
            _awaitsFirstPack = false;

            // Contents that don't save can't be told from the preset, so those are only packed into an empty container.
            if (_container.Empty || !string.IsNullOrEmpty(_container.SetupKey))
            {
                ServerPack();
            }
        }
    }
}
