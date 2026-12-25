using System.Linq;
using System.Collections.Generic;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Character;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using FishNet.Object.Synchronizing;
using SS3D.Rendering.URP;


namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Display clothes on player for all clients.
    /// </summary>
    public class ClothesDisplayer : NetworkActor
    {
        /// <summary>
        /// A small structure containing information regarding clothes on player, to help syncing them over the network.
        /// For each bodypart that can have clothing, it also contains information on the item to display, if it should show or not.
        /// </summary>
        private struct ClothDisplayData
        {
            public ClothType Type;
            public Item ClothToDisplay;

            public ClothDisplayData(ClothType type, Item clothToDisplay)
            {
                Type = type;
                ClothToDisplay = clothToDisplay;
            }
        }

        /// <summary>
        /// The inventory containing the player's clothing slots.
        /// </summary>
        public HumanInventory _inventory;

        /// <summary>
        /// Synced list of body part associated to the clothes on them.
        /// </summary>
        private readonly SyncList<ClothDisplayData> _clothedBodyParts = new SyncList<ClothDisplayData>();

        private readonly HashSet<Renderer> _occludedRenderers = new();
        private readonly Dictionary<SkinnedMeshRenderer, Mesh> _uncoveredMeshes = new();

        /// <summary>
        /// The cloth each body part shows on this client, so a removal can find what to take off.
        /// </summary>
        private readonly Dictionary<ClothType, Item> _shownClothes = new();

        /// <summary>A suit's helmet sweeps on and off the head instead of appearing (armor.md §3); client only.</summary>
        private ClothSweep _sweep;

        /// <summary>The body parts showing a suit's helmet, which sweeps off when it goes.</summary>
        private readonly HashSet<ClothType> _sweepingParts = new();

        private readonly List<(ClothType Type, bool Deployed)> _sweepsDone = new();

        /// <summary>Clothes already on when this client first sees the body (spawn, join) just show; later ones sweep.</summary>
        private float _sweepsFrom = float.MaxValue;

        /// <summary>A helmet this long after the client starts showing the body sweeps on; before that it is the loadout.</summary>
        private const float SweepAfterStartSeconds = 1f;

        /// <summary>
        /// Hides the renderers the worn clothing covers. Human calls it again after respawning the hair, which a hat hides.
        /// </summary>
        public void RefreshOcclusion()
        {
            RestoreOcclusion();
            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            foreach (ClothDisplayData data in _clothedBodyParts)
            {
                // A helmet still sweeping on hides nothing yet: the hair shows where it hasn't reached.
                if (_sweep != null && _sweep.IsDeploying(data.Type)) continue;
                if (data.ClothToDisplay == null || !data.ClothToDisplay.TryGetComponent(out Cloth cloth)) continue;
                foreach (Renderer renderer in renderers)
                {
                    if (cloth.Occludes(renderer))
                    {
                        RendererHiding.Set(renderer, RendererHiding.Reason.CoveredByClothes, true);
                        _occludedRenderers.Add(renderer);
                    }

                    if (renderer is not SkinnedMeshRenderer skin || cloth.BodyMeshOverrides == null) continue;
                    foreach (Cloth.BodyMeshOverride coverage in cloth.BodyMeshOverrides)
                    {
                        if (skin.name != coverage.RendererName || coverage.BodyMesh == null || coverage.CoveredMesh == null) continue;
                        Mesh original = _uncoveredMeshes.TryGetValue(skin, out Mesh saved) ? saved : skin.sharedMesh;
                        // Coverage is authored for a particular mesh, never another species or a replaced limb.
                        if (original != coverage.BodyMesh) continue;
                        _uncoveredMeshes.TryAdd(skin, original);
                        SetBodyMesh(skin, coverage.CoveredMesh);
                    }
                }
            }
        }

        private void RestoreOcclusion()
        {
            foreach (Renderer renderer in _occludedRenderers)
            {
                RendererHiding.Set(renderer, RendererHiding.Reason.CoveredByClothes, false);
            }
            _occludedRenderers.Clear();
            foreach (KeyValuePair<SkinnedMeshRenderer, Mesh> entry in _uncoveredMeshes)
            {
                if (entry.Key != null) SetBodyMesh(entry.Key, entry.Value);
            }
            _uncoveredMeshes.Clear();
        }

        /// <summary>Gives a body renderer another mesh, keeping its shape keys' weights by name (the Item holds outfit uses it too).</summary>
        internal static void SetBodyMesh(SkinnedMeshRenderer renderer, Mesh mesh)
        {
            Mesh previous = renderer.sharedMesh;
            var morphs = new Dictionary<string, float>();
            if (previous != null)
                for (int i = 0; i < previous.blendShapeCount; i++)
                    morphs[previous.GetBlendShapeName(i)] = renderer.GetBlendShapeWeight(i);
            renderer.sharedMesh = mesh;
            for (int i = 0; i < mesh.blendShapeCount; i++)
                renderer.SetBlendShapeWeight(i, morphs.TryGetValue(mesh.GetBlendShapeName(i), out float weight) ? weight : 0f);
        }

        /// <summary>The garment this client shows on <paramref name="type"/>, if any.</summary>
        public bool TryGetShownCloth(ClothType type, out Item item) => _shownClothes.TryGetValue(type, out item) && item != null;

        /// <summary>Whether a suit's helmet is sweeping off <paramref name="type"/>: still seen, though its item is gone.</summary>
        public bool IsSweepingOff(ClothType type) => _sweep != null && _sweep.IsRetracting(type);

        /// <summary>Server: the garment shown on <paramref name="type"/> right now, null for none.</summary>
        public Item ServerShownCloth(ClothType type)
        {
            foreach ((ClothType shownOn, Item item) in ServerShownClothes())
            {
                if (shownOn == type)
                {
                    return item;
                }
            }

            return null;
        }

        /// <summary>Server: the clothes shown right now, with the item each comes from.</summary>
        public IEnumerable<(ClothType Type, Item Item)> ServerShownClothes()
        {
            foreach (ClothDisplayData data in _clothedBodyParts)
            {
                yield return (data.Type, data.ClothToDisplay);
            }
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _inventory.OnContainerContentChanged += HandleContainerContentChanged;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            _sweep = new ClothSweep(transform, GetComponentInChildren<Animator>());
            _sweepsFrom = Time.time + SweepAfterStartSeconds;
            _clothedBodyParts.OnChange += ClothedBodyPartsOnChange;
            foreach (ClothDisplayData data in _clothedBodyParts)
            {
                ClothedBodyPartsOnChange(SyncListOperation.Add, 0, default, data, false);
            }
        }

        private bool TryGetClothedBodyPart(ClothType type, out ClothedBodyPart part)
        {
            part = GetComponentsInChildren<ClothedBodyPart>(true).FirstOrDefault(candidate => candidate.Type == type);
            return part != null;
        }

        public override void OnStopClient()
        {
            _clothedBodyParts.OnChange -= ClothedBodyPartsOnChange;
            _sweep?.End();
            _sweep = null;
            _sweepingParts.Clear();
            _shownClothes.Clear();
            RestoreOcclusion();
            base.OnStopClient();
        }

        public override void OnStopServer()
        {
            _inventory.OnContainerContentChanged -= HandleContainerContentChanged;
            base.OnStopServer();
        }

        /// <summary>
        /// Callback when the syncedList _clothedBodyParts changes. Update the displayed clothes on the player.
        /// </summary>
        private void ClothedBodyPartsOnChange(SyncListOperation op, int index, ClothDisplayData oldData, ClothDisplayData newData, bool asServer)
        {
            if (asServer)
                return;

            switch (op)
            {
                // Show the new cloth on the player
                case SyncListOperation.Add:
                    // A late read after the server despawned the cloth resolves it to null or its prefab asset.
                    if (newData.ClothToDisplay == null || !newData.ClothToDisplay.IsSceneInstance)
                    {
                        return;
                    }

                    if (!TryGetClothedBodyPart(newData.Type, out ClothedBodyPart newClothedBodyPart) || !newData.ClothToDisplay.TryGetComponent(out Cloth newCloth))
                    {
                        Log.Error(this, "Error getting components to display cloth on player");

                        return;
                    }

                    if (!newClothedBodyPart.TryGetComponent(out SkinnedMeshRenderer meshRenderer))
                    {
                        Log.Warning(this, $"no skinned mesh renderer on game object {newClothedBodyPart}, can't display cloth");

                        return;
                    }

                    _sweep?.Cancel(newData.Type);
                    newClothedBodyPart.gameObject.SetActive(true);
                    _shownClothes[newData.Type] = newData.ClothToDisplay;
                    meshRenderer.sharedMesh = newCloth.GetClothMesh(newClothedBodyPart.Type);
                    newClothedBodyPart.ApplyMaterials(meshRenderer, newCloth.WornMaterials);
                    // A suit's helmet sweeps on from the back of the head (owner, 2026-12-20); clothes put on by hand,
                    // and what the body already wore when this client first saw it, just show.
                    bool suitHelmet = SuitBoundItem.IsBound(newData.ClothToDisplay);
                    if (suitHelmet)
                    {
                        _sweepingParts.Add(newData.Type);
                        KeepBloodOnSuit(newData.ClothToDisplay);
                    }
                    else
                    {
                        _sweepingParts.Remove(newData.Type);
                    }

                    if (suitHelmet && Time.time >= _sweepsFrom)
                    {
                        _sweep?.Begin(newData.Type, meshRenderer, deploying: true, CoveredBy(newCloth));
                    }
                    // A new sharedMesh starts with zero shape-key weights; keep it fitted to the body.
                    if (TryGetComponent(out Human human))
                    {
                        human.ReapplyBodyMorphs();
                    }

                    break;

                // Stop displaying cloth on the player. oldData is default on a host (FishNet only fills it when the
                // client keeps its own copy of the list), and default is ShoeLeft, so read the list instead.
                case SyncListOperation.RemoveAt:
                    HideRemovedClothes();

                    break;
            }
            RefreshOcclusion();
        }

        /// <summary>A suit's helmet is a new item each time it deploys, so the worn suit keeps its blood.</summary>
        private void KeepBloodOnSuit(Item helmet)
        {
            if (TryGetShownCloth(ClothType.ExoSuit, out Item suit) && suit.TryGetComponent(out ClothSoot suitMarks)
                && helmet.TryGetComponent(out ClothSoot helmetMarks))
            {
                helmetMarks.ClientKeepBloodOn(suitMarks);
            }
        }

        private void LateUpdate()
        {
            if (_sweep == null)
            {
                return;
            }

            _sweepsDone.Clear();
            _sweep.Tick(Time.deltaTime, _sweepsDone);
            foreach ((ClothType type, bool deployed) in _sweepsDone)
            {
                if (deployed)
                {
                    // On at last: now it hides the hair under it.
                    RefreshOcclusion();
                }
                else if (!_shownClothes.ContainsKey(type) && TryGetClothedBodyPart(type, out ClothedBodyPart part))
                {
                    part.gameObject.SetActive(false);
                }
            }
        }

        /// <summary>
        /// What <paramref name="cloth"/> hides on the head once worn, which a sweeping helmet takes out with it, because it
        /// would poke through the shell until the sweep is done: the hair, beard and eyebrows, and the masks, glasses and
        /// headsets worn under it.
        /// </summary>
        private List<Renderer> CoveredBy(Cloth cloth)
        {
            List<Renderer> covered = new();
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (IsWornOnHead(renderer) && cloth.Occludes(renderer))
                {
                    covered.Add(renderer);
                }
            }

            return covered;
        }

        private static bool IsWornOnHead(Renderer renderer)
        {
            if (HumanoidStyleApplier.IsHeadHair(renderer.transform) || HumanoidStyleApplier.IsFacialStyle(renderer.transform))
            {
                return true;
            }

            // A part nothing is worn on is off, and has nothing to take out.
            return renderer.TryGetComponent(out ClothedBodyPart part) && part.gameObject.activeSelf
                && Cloth.HardsuitHelmetOccludedClothTypes.Contains(part.Type);
        }

        /// <summary>
        /// Takes off every shown cloth whose body part no longer has an entry in the synced list.
        /// </summary>
        private void HideRemovedClothes()
        {
            foreach (ClothType type in _shownClothes.Keys.ToList())
            {
                if (_clothedBodyParts.Any(data => data.Type == type))
                {
                    continue;
                }

                _shownClothes.TryGetValue(type, out Item removed);
                _shownClothes.Remove(type);
                if (TryGetClothedBodyPart(type, out ClothedBodyPart bodyPart))
                {
                    // A suit's helmet sweeps back off the head and hides when it is gone (LateUpdate), and what it
                    // covered (hair, glasses) comes back behind it, not all at once while the helmet is still there.
                    IEnumerable<Renderer> covered = removed != null && removed.TryGetComponent(out Cloth removedCloth)
                        ? CoveredBy(removedCloth)
                        : null;
                    bool sweepsOff = _sweepingParts.Remove(type) && _sweep != null && bodyPart.gameObject.activeSelf
                        && bodyPart.TryGetComponent(out SkinnedMeshRenderer skin)
                        && _sweep.Begin(type, skin, deploying: false, covered);
                    if (!sweepsOff)
                    {
                        bodyPart.gameObject.SetActive(false);
                    }
                }
            }
        }

        /// <summary>
        /// When the content of a container change, check if it should display or remove display of some clothes.
        /// </summary>
        public void HandleContainerContentChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type)
        {
            if (this.RefuseOnClient()) return;
            // If it's not a cloth type container.
            // It'd be probably better to just create "cloth container" inheriting from container to easily test that.
            if (!container.TryGetComponent(out ClothContainer clothContainer))
            {
                return;
            }

            switch (type)
            {
                case ContainerChangeType.Add:
                    AddCloth(newItem, clothContainer);

                    break;
                case ContainerChangeType.Remove:
                    RemoveCloth(oldItem, clothContainer);

                    break;
            }
        }

        /// <summary>
        /// Adds a cloth to the synced list, making a few checks to find where to add it, if possible.
        /// </summary>
        /// <param name="item"> The item to add, it should have a Cloth component on it.</param>
        /// <param name="container">The cloth container in which the item is being added to.</param>
        private void AddCloth(Item item, ClothContainer container)
        {
            if (!item || !item.GetComponent<Cloth>())
            {
                return;
            }

            if (TryGetClothedBodyPart(container.ClothType, out _))
            {
                _clothedBodyParts.Add(new(container.ClothType, item));
            }

            // A pair dresses both sides, as long as the other side is still on the body.
            if (PairedClothing.TryGetOtherSide(container.ClothType, out ClothType otherCloth, out ContainerType otherContainer)
                && _inventory.TryGetTypeContainer(otherContainer, 0, out _)
                && TryGetClothedBodyPart(otherCloth, out _))
            {
                _clothedBodyParts.Add(new(otherCloth, item));
            }
        }

        /// <summary>
        /// Remove a cloth from the synced list, check if it's there before removing.
        /// </summary>
        /// <param name="item">The item to add, it should have a Cloth component on it.</param>
        /// <param name="container">The cloth container in which the item is being removed from.</param>
        private void RemoveCloth(Item item, ClothContainer container)
        {
            if (!item || !item.GetComponent<Cloth>())
            {
                return;
            }

            // A pair shows on both sides, so remove everything this item dresses.
            for (int i = _clothedBodyParts.Count - 1; i >= 0; i--)
            {
                if (_clothedBodyParts[i].ClothToDisplay == item)
                {
                    _clothedBodyParts.RemoveAt(i);
                }
            }
        }
    }
}
