using System;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// The labels a hand labeler stuck on things (/tg/ <c>datum/component/label</c>), for every peer: a labelled thing's name
    /// reads "crate (label)" wherever it is named (<see cref="Item.Name"/>, examine). Any networked object can carry one, and
    /// what covers it (a wrapped locker's paper) carries its own, gone with the paper. Labels last as long as the object and
    /// aren't saved with maps. Lives on the <c>NetworkSystemsHub</c> (NameLabelHubRecipe).
    /// </summary>
    public sealed class NameLabelSubSystem : NetworkSubSystem
    {
        // By object id, doubled: the odd key is the label on its cover.
        private readonly SyncDictionary<int, string> _labels = new();

        /// <summary>The label on <paramref name="thing"/>, or on what covers it; null when there is none.</summary>
        public static string LabelOf(NetworkObject thing, bool onCover = false) =>
            thing != null && thing.IsSpawned && SubSystems.TryGet(out NameLabelSubSystem labels)
            && labels._labels.TryGetValue(KeyOf(thing, onCover), out string label) ? label : null;

        /// <summary><paramref name="name"/> as it reads with the label on.</summary>
        public static string Labelled(string name, string label) => string.IsNullOrEmpty(label) ? name : $"{name} ({label})";

        /// <summary>Server: sticks <paramref name="label"/> on, over any it had; null or empty takes it off.</summary>
        public void ServerSet(NetworkObject thing, string label, bool onCover = false)
        {
            if (this.RefuseOnClient()) return;
            if (thing == null || !thing.IsSpawned)
            {
                return;
            }

            int key = KeyOf(thing, onCover);
            if (string.IsNullOrEmpty(label))
            {
                _labels.Remove(key);
                return;
            }

            _labels[key] = label;

            // Object ids are used again, so a label must not outlive its object.
            if (!thing.TryGetComponent(out LabelledObject _))
            {
                thing.gameObject.AddComponent<LabelledObject>().Watch(() => Forget(key));
            }
        }

        public override void OnStopServer()
        {
            _labels.Clear();
            base.OnStopServer();
        }

        private static int KeyOf(NetworkObject thing, bool onCover) => (thing.ObjectId * 2) + (onCover ? 1 : 0);

        private void Forget(int key)
        {
            if (IsServerInitialized)
            {
                _labels.Remove(key & ~1);
                _labels.Remove(key | 1);
            }
        }

        /// <summary>Server only, on a labelled object while it lives: tells when it goes.</summary>
        private sealed class LabelledObject : MonoBehaviour
        {
            private Action _gone;

            public void Watch(Action gone) => _gone = gone;

            private void OnDestroy() => _gone?.Invoke();
        }
    }
}
