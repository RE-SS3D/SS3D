using System.Collections.Generic;
using SS3D.Rendering.URP;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;
using Cloth = SS3D.Systems.Inventory.Containers.Cloth;
#if UNITY_EDITOR
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Roles;
#endif

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// What the Item holds mode's body wears: nothing, or a job's worn clothes (its loadout, as a round spawns it), to see a
    /// hold against sleeves, gloves and armour. Only on the viewer's offline body, never a networked item: each clothed part
    /// takes the mesh of the first worn item that has one for it (as the lobby's preview dresses its dummy), and what the
    /// clothes cover is hidden or swapped for its covered mesh, as <see cref="ClothesDisplayer"/> does in game. Taken off when
    /// the mode ends. The jobs are read from the project, so outside the Editor there are none to pick.
    /// </summary>
    internal sealed class ViewerHoldOutfit
    {
        /// <summary>Where the jobs' loadouts live.</summary>
        private const string LoadoutRoot = "Assets/Content/Data/Roles/Loadouts";

        private readonly ProceduralAnimationViewer _viewer;
        private readonly List<(string Label, List<Cloth> Worn)> _outfits = new() { ("NONE", new List<Cloth>()) };

        // What dressing changed, put back when the outfit comes off: the clothed parts as they were, the body renderers the
        // clothes hide, and the body meshes swapped for their covered ones.
        private readonly List<(ClothedBodyPart Part, SkinnedMeshRenderer Renderer, bool Active, Mesh Mesh, Material[] Materials)> _parts = new();
        private readonly HashSet<Renderer> _hidden = new();
        private readonly Dictionary<SkinnedMeshRenderer, Mesh> _uncovered = new();
        private bool _loaded;
        private int _index;

        internal ViewerHoldOutfit(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        /// <summary>The outfits to pick from, none first.</summary>
        internal int Count => _outfits.Count;

        /// <summary>The outfit worn: 0 is none.</summary>
        internal int Index => _index;

        /// <summary>The outfit's name for its chip: NONE, or the job's.</summary>
        internal string LabelOf(int index) => _outfits[index].Label;

        /// <summary>Reads the jobs' loadouts once: each one with clothes is an outfit, named by its job.</summary>
        internal void Load()
        {
            if (_loaded)
            {
                return;
            }

            _loaded = true;
#if UNITY_EDITOR
            foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:RoleLoadout", new[] { LoadoutRoot }))
            {
                RoleLoadout loadout = UnityEditor.AssetDatabase.LoadAssetAtPath<RoleLoadout>(UnityEditor.AssetDatabase.GUIDToAssetPath(guid));
                if (loadout == null || loadout.EquipmentAssets == null)
                {
                    continue;
                }

                List<Cloth> worn = new();
                foreach (KeyValuePair<ContainerType, ObjectAssetReference> equipment in loadout.EquipmentAssets)
                {
                    // A reference's id is its prefab's GUID (ObjectAssetReference.Editor).
                    string path = equipment.Value != null ? UnityEditor.AssetDatabase.GUIDToAssetPath(equipment.Value.Id) : null;
                    GameObject prefab = string.IsNullOrEmpty(path) ? null : UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (prefab != null && prefab.TryGetComponent(out Cloth cloth))
                    {
                        worn.Add(cloth);
                    }
                }

                if (worn.Count > 0)
                {
                    _outfits.Add((JobName(loadout.name), worn));
                }
            }
#endif
        }

        /// <summary>Wears outfit <paramref name="index"/> (0 takes the clothes off).</summary>
        internal void Pick(int index)
        {
            _index = Mathf.Clamp(index, 0, _outfits.Count - 1);
            Dress();
        }

        /// <summary>Puts the picked outfit on the viewer's body, in place of anything it wore.</summary>
        internal void Dress()
        {
            Strip();
            GameObject body = _viewer.Procedural;
            if (body == null || _index == 0)
            {
                return;
            }

            List<Cloth> worn = _outfits[_index].Worn;
            foreach (ClothedBodyPart part in body.GetComponentsInChildren<ClothedBodyPart>(true))
            {
                if (!part.TryGetComponent(out SkinnedMeshRenderer renderer) || !TryCover(worn, part.Type, out Cloth source, out Mesh mesh))
                {
                    continue;
                }

                _parts.Add((part, renderer, part.gameObject.activeSelf, renderer.sharedMesh, renderer.sharedMaterials));
                renderer.sharedMesh = mesh;
                part.ApplyMaterials(renderer, source.WornMaterials);
                part.gameObject.SetActive(true);
            }

            foreach (Renderer renderer in body.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Cloth cloth in worn)
                {
                    Cover(cloth, renderer);
                }
            }
        }

        /// <summary>Takes the outfit off: the body as it was before.</summary>
        internal void Strip()
        {
            foreach (Renderer renderer in _hidden)
            {
                RendererHiding.Set(renderer, RendererHiding.Reason.CoveredByClothes, false);
            }

            _hidden.Clear();
            foreach (KeyValuePair<SkinnedMeshRenderer, Mesh> entry in _uncovered)
            {
                if (entry.Key != null)
                {
                    ClothesDisplayer.SetBodyMesh(entry.Key, entry.Value);
                }
            }

            _uncovered.Clear();
            foreach ((ClothedBodyPart part, SkinnedMeshRenderer renderer, bool active, Mesh mesh, Material[] materials) in _parts)
            {
                if (part != null && renderer != null)
                {
                    renderer.sharedMesh = mesh;
                    renderer.sharedMaterials = materials;
                    part.gameObject.SetActive(active);
                }
            }

            _parts.Clear();
        }

        /// <summary>The first worn item that shows on <paramref name="part"/> on a whole body, and its mesh there.</summary>
        private static bool TryCover(List<Cloth> worn, ClothType part, out Cloth source, out Mesh mesh)
        {
            foreach (Cloth cloth in worn)
            {
                if (cloth != null && PairedClothing.ShowsOnIntactBody(cloth, part, out mesh))
                {
                    source = cloth;
                    return true;
                }
            }

            source = null;
            mesh = null;
            return false;
        }

        /// <summary>Hides <paramref name="renderer"/> if <paramref name="cloth"/> covers it, or swaps its mesh for the covered one (ankles left showing).</summary>
        private void Cover(Cloth cloth, Renderer renderer)
        {
            if (cloth == null)
            {
                return;
            }

            if (cloth.Occludes(renderer) && _hidden.Add(renderer))
            {
                RendererHiding.Set(renderer, RendererHiding.Reason.CoveredByClothes, true);
            }

            if (renderer is not SkinnedMeshRenderer skin || cloth.BodyMeshOverrides == null)
            {
                return;
            }

            foreach (Cloth.BodyMeshOverride coverage in cloth.BodyMeshOverrides)
            {
                Mesh original = _uncovered.TryGetValue(skin, out Mesh saved) ? saved : skin.sharedMesh;
                // Coverage is made for one body mesh, never another species' or a replaced limb's.
                if (skin.name != coverage.RendererName || coverage.BodyMesh == null || coverage.CoveredMesh == null || original != coverage.BodyMesh)
                {
                    continue;
                }

                _uncovered.TryAdd(skin, original);
                ClothesDisplayer.SetBodyMesh(skin, coverage.CoveredMesh);
            }
        }

        /// <summary>"EngineerLoadout" as "ENGINEER".</summary>
        private static string JobName(string loadout)
        {
            const string suffix = "Loadout";
            string job = loadout.EndsWith(suffix) ? loadout.Substring(0, loadout.Length - suffix.Length) : loadout;
            return job.ToUpperInvariant();
        }
    }
}
