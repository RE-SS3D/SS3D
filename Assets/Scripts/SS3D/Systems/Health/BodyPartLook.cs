using System;
using Coimbra;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Character;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// A body part item's look, taken from the body it came off (<see cref="ServerCopy(Component, GameObject, float)"/>):
    /// the character's skin and eye colour, body shape and height, on a head its hair, beard and eyebrows, and blood, so
    /// a cut-off or gibbed part matches who it belonged to, on every client and for a player who joins later. The blood
    /// is the station shader's (StationBlood.hlsl): blotches all over at the part's level, soaked solid near where it was
    /// cut off. Only the part items carry it: the parts nested in the human prefabs have it removed, since the living
    /// body draws them itself. A loose part drops the unbound copy of its mesh it keeps on its root for the living body.
    /// </summary>
    public sealed class BodyPartLook : NetworkActor
    {
        private const string SkinMaterial = "HumanSkin";
        private const string EyeMaterial = "HumanEye";

        // The shader's room for cuts (_SS3DBloodCuts).
        private const int MostCuts = 6;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int BloodId = Shader.PropertyToID("_SS3DBlood");
        private static readonly int BloodCutsId = Shader.PropertyToID("_SS3DBloodCuts");

        [Tooltip("What the character's height scales: the part's drawn model, not its networked root.")]
        [SerializeField] private Transform _model;

        [Tooltip("Drawn only until the body's own styles are put on: a head's default hair and eyebrows.")]
        [SerializeField] private Renderer[] _replacedByStyles = Array.Empty<Renderer>();

        [Tooltip("Where the part was cut off its body, in its drawn mesh's own space (the model's first child): its blood "
                 + "soaks in there. Set by the bake.")]
        [SerializeField] private Vector3[] _cuts = Array.Empty<Vector3>();

        private readonly SyncVar<CharacterAppearance> _appearance = new();

        // How bloody, 0..1. Above zero once the part is copied off a body: a part that never was keeps its prefab look.
        private readonly SyncVar<float> _blood = new();

        private readonly Vector4[] _cutsInMesh = new Vector4[MostCuts];
        private bool _isStyleReplaced;

        /// <summary>
        /// Server: gives <paramref name="part"/> the look of the character <paramref name="body"/> is, cut off: as bloody
        /// as <paramref name="blood"/> (0..1). Nothing when either has none.
        /// </summary>
        public static void ServerCopy(Component part, GameObject body, float blood)
        {
            if (part == null || body == null || !part.TryGetComponent(out BodyPartLook look)
                || !body.TryGetComponent(out Human human) || !look.IsServerInitialized)
            {
                return;
            }

            look._appearance.Value = human.Appearance;
            look._blood.Value = Mathf.Clamp(blood, 0.01f, 1f);
        }

        /// <summary>Server: <see cref="ServerCopy(Component, GameObject, float)"/> for a part cut off a living body.</summary>
        public static void ServerCopy(Component part, GameObject body)
        {
            GibVfxCatalog catalog = GibVfxCatalog.Instance;
            ServerCopy(part, body, catalog != null ? catalog.SeveredBlood : 0.2f);
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _appearance.OnChange += OnLookChange;
            _blood.OnChange += OnLookChange;
            DropUnboundCopies();
        }

        // The root keeps the body part's skinned mesh, unbound, for the living body that nests this prefab. On a loose
        // part it is a second copy of the drawn model; the prefab has it off, but showing an item turns its renderers on.
        private void DropUnboundCopies()
        {
            Transform model = _model != null ? _model : transform;
            foreach (SkinnedMeshRenderer skin in GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!skin.transform.IsChildOf(model) && !IsBound(skin))
                {
                    Destroy(skin);
                }
            }
        }

        private static bool IsBound(SkinnedMeshRenderer skin)
        {
            foreach (Transform bone in skin.bones)
            {
                if (bone != null)
                {
                    return true;
                }
            }

            return false;
        }

        // Either value can arrive first, and both together; applying is safe to repeat.
        private void OnLookChange<T>(T previous, T next, bool asServer)
        {
            // A host gets both calls on the one object.
            if (!asServer && IsServerInitialized)
            {
                return;
            }

            Apply();
        }

        private void Apply()
        {
            if (_blood.Value <= 0f)
            {
                return;
            }

            CharacterAppearance appearance = _appearance.Value;
            Transform model = _model != null ? _model : transform;
            BodyPartBones bones = model.GetComponentInChildren<BodyPartBones>(true);

            // A head shows what its body did: its own styles, or none at all for a body with no look set (a dummy),
            // whose hair group is off. Before the sliders: the styles hang off the head bone and its mesh doesn't, so they
            // can't copy them from it.
            Transform head = BodyPartBones.FindBone(model, "head");
            if (head != null)
            {
                ReplaceDefaultStyles();
                if (appearance.IsSet)
                {
                    ApplyStyles(head, appearance);
                }
            }

            if (appearance.IsSet)
            {
                // The height scales the part about its first bone, so a part put where the body's bone was stays there.
                Transform anchor = bones != null && bones.RootBone != null ? bones.RootBone : model;
                Vector3 anchored = anchor.position;
                HumanoidMorphApplier.Apply(model.gameObject, appearance.Female, appearance.Breasts, appearance.Fat,
                    appearance.Muscle, appearance.Jaw, appearance.Height, model);
                model.position += anchored - anchor.position;

                // The model was rescaled: the dangling bones' joints take their new length.
                if (bones != null)
                {
                    bones.Refit();
                }
            }

            Paint(model, appearance);
        }

        // Skin and eye colour, and blood, on every material of the part's own renderers (not the styles grown on it).
        private void Paint(Transform model, CharacterAppearance appearance)
        {
            Transform mesh = model.childCount > 0 ? model.GetChild(0) : model;
            int cuts = Mathf.Min(_cuts.Length, MostCuts);
            GibVfxCatalog catalog = GibVfxCatalog.Instance;
            float reach = catalog != null ? catalog.CutBloodReach : 0.15f;
            float seed = ObjectId % 97 * 1.37f;

            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (IsStyle(renderer.transform))
                {
                    continue;
                }

                // The cuts in this renderer's mesh space: the drawn mesh's own, or carried over to a mesh beside it.
                for (int c = 0; c < MostCuts; c++)
                {
                    Vector3 cut = c < cuts ? _cuts[c] : Vector3.zero;
                    if (renderer.transform != mesh)
                    {
                        cut = renderer.transform.InverseTransformPoint(mesh.TransformPoint(cut));
                    }

                    _cutsInMesh[c] = new Vector4(cut.x, cut.y, cut.z, reach);
                }

                bool hasRest = renderer is SkinnedMeshRenderer skin && skin.sharedMesh != null
                               && skin.sharedMesh.HasVertexAttribute(VertexAttribute.TexCoord3);
                Vector4 blood = new(_blood.Value, seed, hasRest ? 1f : 0f, cuts);

                Material[] materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    MaterialPropertyBlock block = new();
                    renderer.GetPropertyBlock(block, i);
                    string material = materials[i] != null ? materials[i].name : null;
                    if (appearance.IsSet && material is SkinMaterial or EyeMaterial)
                    {
                        Color colour = material == SkinMaterial ? appearance.SkinColor : appearance.EyeColor;
                        block.SetColor(ColorId, colour);
                        block.SetColor(BaseColorId, colour);
                    }

                    block.SetVector(BloodId, blood);
                    block.SetVectorArray(BloodCutsId, _cutsInMesh);
                    renderer.SetPropertyBlock(block, i);
                }
            }
        }

        private static bool IsStyle(Transform transform)
        {
            for (Transform t = transform; t != null; t = t.parent)
            {
                if (HumanoidStyleApplier.IsStyleSocket(t.name))
                {
                    return true;
                }
            }

            return false;
        }

        // The head prefab's default hair and eyebrows, which the living body never shows.
        private void ReplaceDefaultStyles()
        {
            if (_isStyleReplaced)
            {
                return;
            }

            _isStyleReplaced = true;
            foreach (Renderer replaced in _replacedByStyles)
            {
                if (replaced != null)
                {
                    replaced.gameObject.Dispose(true);
                }
            }
        }

        // A head grows the body's own hair, beard and eyebrows on its baked head bone, where the living body's are.
        private static void ApplyStyles(Transform head, CharacterAppearance appearance)
        {
            IHumanoidStyleSource styles = HumanoidStyleSource.Current;
            if (styles == null)
            {
                return;
            }

            HumanoidStyleApplier.ApplyFace(head.gameObject, appearance.SkinColor, appearance.EyeColor,
                styles.GetEyebrowStyle(appearance.EyebrowStyle), appearance.EyebrowColor);
            HumanoidStyleApplier.Apply(head.gameObject, styles.GetHairStyle(appearance.HairStyle),
                styles.GetBeardStyle(appearance.BeardStyle), appearance.HairColor, appearance.BeardColor);
        }
    }
}
