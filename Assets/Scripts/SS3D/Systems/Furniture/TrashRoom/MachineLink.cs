using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>
    /// The number that ties a control to what it works (/tg/ <c>id</c>): a lever to its belts, a button to its blast doors
    /// and mass drivers, a console to its stacker. Mappers set it in the map editor. In a round, as in /tg/, a lever numbers the
    /// belts it is put down for (<see cref="ConveyorBuilding"/>) and a multitool takes a stacking console's link to its machine
    /// (<see cref="LinkMemory"/>). Everything on one map with the same number belongs together. 0 is linked to nothing.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MachineLink : NetworkBehaviour, IInteractionTarget, IEditableSetup
    {
        internal const int Highest = 999;

        /// <summary>Before the console's window (<c>OpenMachineInterfaceInteraction</c>, 60), which a click would open otherwise.</summary>
        internal const int SavePriority = 65;

        private readonly SyncVar<int> _id = new();

        // Set by a map load before the object is on the network.
        private int _setUp;
        private IInteraction[] _interactions;

        public int Id => IsSpawned ? _id.Value : _setUp;

        string IPersistentSetup.SetupKey => "machine.link";

        string IEditableSetup.SetupTitle => "Link";

        private void OnEnable() => SceneRegistry<MachineLink>.Register(this);

        private void OnDisable() => SceneRegistry<MachineLink>.Unregister(this);

        public override void OnStartServer()
        {
            base.OnStartServer();
            _id.Value = _setUp;
        }

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[]
            {
                new MachineToolVerb("link.save", SavePriority, InteractionIconLookup.Configure, () => "Save link", ServerSave,
                    use => TryGetComponent(out StackingConsole _) && TryGetMemory(use, out LinkMemory _)),
                new MachineToolVerb("link.set", 42, InteractionIconLookup.Configure, () => "Link to saved console", ServerLink,
                    use => TryGetComponent(out StackingMachine _) && TryGetMemory(use, out LinkMemory _)),
            };

        /// <summary>
        /// Fills <paramref name="results"/> with every <typeparamref name="T"/> linked to this, itself left out. Works on
        /// every peer.
        /// </summary>
        public void Collect<T>(List<T> results)
            where T : class => Collect(Id, Map, results, this);

        /// <summary>The same for everything on <paramref name="map"/> with number <paramref name="id"/>, but <paramref name="except"/>.</summary>
        internal static void Collect<T>(int id, int map, List<T> results, MachineLink except = null)
            where T : class
        {
            results.Clear();
            if (id == 0)
            {
                return;
            }

            IReadOnlyList<MachineLink> all = SceneRegistry<MachineLink>.All;
            for (int i = 0; i < all.Count; i++)
            {
                MachineLink link = all[i];
                if (link != null && link != except && link.Id == id && link.TryGetComponent(out T linked)
                    && TileMaps.TileOf(link.transform).MapId == map)
                {
                    results.Add(linked);
                }
            }
        }

        string IPersistentSetup.CaptureSetup() => _setUp == 0 ? null : JsonUtility.ToJson(new LinkSetup { id = _setUp });

        void IPersistentSetup.RestoreSetup(string json) =>
            Set(string.IsNullOrEmpty(json) ? 0 : JsonUtility.FromJson<LinkSetup>(json).id);

        object IEditableSetup.DescribeSetup() => new LinkSetup { id = _setUp };

        bool IEditableSetup.ShowsSetupField(string field) => true;

        void IEditableSetup.ApplyEditedSetup(object setup) => Set(((LinkSetup)setup).id);

        internal int Map => TileMaps.TileOf(transform).MapId;

        private static bool TryGetMemory(InteractionEvent use, out LinkMemory memory)
        {
            Item held = HeldItems.GetHeldItem(use);
            memory = null;
            return held != null && held.TryGetComponent(out memory);
        }

        private void ServerSave(InteractionEvent use)
        {
            if (!IsServerInitialized || !TryGetMemory(use, out LinkMemory memory))
            {
                return;
            }

            if (Id == 0)
            {
                Set(UnusedId());
            }

            memory.ServerSave(Id, Map);
            Tell(use, ActionMessageKeys.MachineLinkSaved);
        }

        private void ServerLink(InteractionEvent use)
        {
            if (!IsServerInitialized || !TryGetMemory(use, out LinkMemory memory))
            {
                return;
            }

            int id = memory.On(Map);
            if (id == 0)
            {
                if (SubSystems.TryGet(out ActionMessageSubSystem messages))
                {
                    messages.Warn(ActionMessageKeys.MachineLinkEmpty, InteractionActor.Of(use));
                }

                return;
            }

            // As /tg/'s console, which knows one machine: the one it had is let go.
            List<StackingMachine> had = new();
            Collect(id, Map, had, this);
            foreach (StackingMachine machine in had)
            {
                machine.GetComponent<MachineLink>().Set(0);
            }

            Set(id);
            Tell(use, ActionMessageKeys.MachineLinkSet);
        }

        private void Tell(InteractionEvent use, string key)
        {
            if (SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.TellActor(key, InteractionActor.Of(use), NetworkObject);
            }
        }

        /// <summary>The lowest number nothing on this map has.</summary>
        internal int UnusedId()
        {
            HashSet<int> used = new();
            foreach (MachineLink link in SceneRegistry<MachineLink>.All)
            {
                if (link != null && link.Map == Map)
                {
                    used.Add(link.Id);
                }
            }

            int id = 1;
            while (id < Highest && used.Contains(id))
            {
                id++;
            }

            return id;
        }

        internal void Set(int id)
        {
            _setUp = Mathf.Clamp(id, 0, Highest);
            if (IsSpawned && IsServerInitialized)
            {
                _id.Value = _setUp;
            }
        }

        [Serializable]
        private sealed class LinkSetup
        {
            [SetupField("Link number", Min = 0, Max = Highest)]
            public int id;
        }
    }
}
