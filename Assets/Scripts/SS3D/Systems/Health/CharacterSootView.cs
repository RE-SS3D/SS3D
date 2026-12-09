using System.Collections.Generic;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Client: draws a person's soot (<see cref="CharacterSoot"/>) through the station shader (<c>Station_CharacterSoot</c>
    /// in <c>StationScorch.hlsl</c>). A worn jumpsuit is one mesh over five zones and the meshes can't be read on the CPU,
    /// so the shader finds each pixel's zone itself: every frame this sends sixteen bone capsules (a rigid bone frame and
    /// the capsule's end in it, with its zone) and the eight-zone levels for each renderer. The pattern is laid out in the
    /// nearest bone's frame, so it moves with the limb.
    /// </summary>
    public sealed class CharacterSootView
    {
        private const int CapsuleCount = 16;

        private static readonly int CountId = Shader.PropertyToID("_SS3DSootCount");
        private static readonly int BonesId = Shader.PropertyToID("_SS3DSootBones");
        private static readonly int EndsId = Shader.PropertyToID("_SS3DSootBoneEnds");
        private static readonly int LevelsId = Shader.PropertyToID("_SS3DSootLevels");

        /// <summary>The skin renderers that show the body's soot (organs, eyes and hair don't).</summary>
        private static readonly HashSet<string> BodyRendererNames = new()
        {
            "HumanHead", "Human Ear Right", "Human Ear Left", "HumanTorso", "HumanArmLeft", "HumanArmRight",
            "HumanLegLeft", "HumanLegRight", "Human Foot Right", "Human Foot Left", "HumanHandRight", "HumanHandLeft",
            "UnderwearTop", "UnderwearBottom", "Socks",
        };

        private struct Capsule
        {
            public string Start;
            public string End;
            public BodyZone Zone;
            /// <summary>No end bone: the capsule runs this far up the character from the start bone.</summary>
            public float Up;
        }

        // The rig's bones (Human.fbx); upper arm to fingers and thigh to toes, so a bent elbow or knee still fits.
        private static readonly Capsule[] Capsules =
        {
            new() { Start = "neck", Zone = BodyZone.Head, Up = 0.3f },
            new() { Start = "spine", End = "chest", Zone = BodyZone.Chest },
            new() { Start = "chest", End = "neck", Zone = BodyZone.Chest },
            new() { Start = "hips", End = "spine", Zone = BodyZone.Groin },
            new() { Start = "upper_arm_l", End = "forearm_l", Zone = BodyZone.LeftArm },
            new() { Start = "forearm_l", End = "hand_l", Zone = BodyZone.LeftArm },
            new() { Start = "hand_l", End = "c_middle1_l", Zone = BodyZone.LeftArm },
            new() { Start = "upper_arm_r", End = "forearm_r", Zone = BodyZone.RightArm },
            new() { Start = "forearm_r", End = "hand_r", Zone = BodyZone.RightArm },
            new() { Start = "hand_r", End = "c_middle1_r", Zone = BodyZone.RightArm },
            new() { Start = "thigh_l", End = "lower_leg_l", Zone = BodyZone.LeftLeg },
            new() { Start = "lower_leg_l", End = "foot_l", Zone = BodyZone.LeftLeg },
            new() { Start = "foot_l", End = "toes_l", Zone = BodyZone.LeftLeg },
            new() { Start = "thigh_r", End = "lower_leg_r", Zone = BodyZone.RightLeg },
            new() { Start = "lower_leg_r", End = "foot_r", Zone = BodyZone.RightLeg },
            new() { Start = "foot_r", End = "toes_r", Zone = BodyZone.RightLeg },
        };

        private readonly Transform _root;
        private readonly Transform[] _starts = new Transform[CapsuleCount];
        private readonly Transform[] _ends = new Transform[CapsuleCount];
        private readonly Matrix4x4[] _bones = new Matrix4x4[CapsuleCount];
        private readonly Vector4[] _boneEnds = new Vector4[CapsuleCount];
        private readonly Vector4[] _bodyLevels = new Vector4[2];
        private readonly Vector4[] _garmentLevels = new Vector4[2];
        private readonly List<SkinnedMeshRenderer> _bodyRenderers = new();
        private readonly List<(SkinnedMeshRenderer Renderer, ClothType Type)> _garmentRenderers = new();
        private readonly List<Material> _materials = new();
        private readonly MaterialPropertyBlock _block = new();
        private readonly HashSet<Renderer> _sooted = new();
        private readonly bool _rigFound;

        public CharacterSootView(Transform root)
        {
            _root = root;
            var bonesByName = new Dictionary<string, Transform>();
            foreach (SkinnedMeshRenderer renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                foreach (Transform bone in renderer.bones)
                {
                    if (bone != null)
                        bonesByName.TryAdd(bone.name, bone);
                }

                if (renderer.TryGetComponent(out ClothedBodyPart part))
                    _garmentRenderers.Add((renderer, part.Type));
                else if (BodyRendererNames.Contains(renderer.name))
                    _bodyRenderers.Add(renderer);
            }

            _rigFound = true;
            for (int i = 0; i < CapsuleCount; i++)
            {
                _rigFound &= bonesByName.TryGetValue(Capsules[i].Start, out _starts[i]);
                if (Capsules[i].End != null)
                    _rigFound &= bonesByName.TryGetValue(Capsules[i].End, out _ends[i]);
            }
        }

        /// <summary>Every capsule's bones were found; without them nothing is drawn.</summary>
        public bool RigFound => _rigFound;

        public void Draw(HealthSnapshot health, ClothesDisplayer clothes)
        {
            if (!_rigFound)
                return;

            bool bodySooted = FillBodyLevels(health);
            bool anyGarmentSooted = false;
            foreach ((SkinnedMeshRenderer _, ClothType type) in _garmentRenderers)
                anyGarmentSooted |= GarmentSoot(clothes, type) != 0UL;

            if (!bodySooted && !anyGarmentSooted)
            {
                if (_sooted.Count > 0)
                    Clear();
                return;
            }

            // Off every camera (shadows included): the bones would only be read for nothing.
            if (!AnyVisible())
                return;

            UpdateCapsules();
            foreach (SkinnedMeshRenderer renderer in _bodyRenderers)
                Apply(renderer, bodySooted ? _bodyLevels : null);

            foreach ((SkinnedMeshRenderer renderer, ClothType type) in _garmentRenderers)
            {
                ulong packed = GarmentSoot(clothes, type);
                if (packed != 0UL)
                    FillGarmentLevels(packed);
                Apply(renderer, packed != 0UL ? _garmentLevels : null);
            }
        }

        /// <summary>Turns the soot off on every renderer.</summary>
        public void Clear()
        {
            foreach (SkinnedMeshRenderer renderer in _bodyRenderers)
                Apply(renderer, null);
            foreach ((SkinnedMeshRenderer renderer, ClothType _) in _garmentRenderers)
                Apply(renderer, null);
        }

        private static ulong GarmentSoot(ClothesDisplayer clothes, ClothType type) =>
            clothes.TryGetShownCloth(type, out Item item) && item.TryGetComponent(out ClothSoot soot) ? soot.Packed : 0UL;

        private bool AnyVisible()
        {
            foreach (SkinnedMeshRenderer renderer in _bodyRenderers)
            {
                if (renderer != null && renderer.isVisible)
                    return true;
            }

            foreach ((SkinnedMeshRenderer renderer, ClothType _) in _garmentRenderers)
            {
                if (renderer != null && renderer.isVisible)
                    return true;
            }

            return false;
        }

        private bool FillBodyLevels(HealthSnapshot health)
        {
            bool any = false;
            for (int zone = 0; zone < 8; zone++)
            {
                float level = zone < HealthConstants.ZoneCount
                    ? CharacterSootRules.BodyLevel(health.GetZoneBurn((BodyZone)zone))
                    : 0f;
                any |= level > 0f;
                SetLevel(_bodyLevels, zone, level);
            }

            return any;
        }

        private void FillGarmentLevels(ulong packed)
        {
            for (int zone = 0; zone < 8; zone++)
                SetLevel(_garmentLevels, zone, zone < HealthConstants.ZoneCount ? CharacterSootRules.Level(packed, zone) : 0f);
        }

        private static void SetLevel(Vector4[] levels, int zone, float level)
        {
            Vector4 v = levels[zone / 4];
            v[zone % 4] = level;
            levels[zone / 4] = v;
        }

        private void UpdateCapsules()
        {
            for (int i = 0; i < CapsuleCount; i++)
            {
                Transform start = _starts[i];
                // Rigid: a scaled bone must not stretch the distances the shader compares or the pattern's size.
                Matrix4x4 worldToBone = Matrix4x4.TRS(start.position, start.rotation, Vector3.one).inverse;
                Vector3 endWorld = _ends[i] != null ? _ends[i].position : start.position + _root.up * Capsules[i].Up;
                Vector3 end = worldToBone.MultiplyPoint3x4(endWorld);
                _bones[i] = worldToBone;
                _boneEnds[i] = new Vector4(end.x, end.y, end.z, (float)Capsules[i].Zone);
            }
        }

        // Per material slot, read first: the style applier tints skin through the same slot blocks. A renderer that was
        // never sooted is left alone, so clean clothes on a burnt body cost nothing each frame.
        private void Apply(SkinnedMeshRenderer renderer, Vector4[] levels)
        {
            if (renderer == null || (levels == null && !_sooted.Remove(renderer)))
                return;

            if (levels != null)
                _sooted.Add(renderer);

            renderer.GetSharedMaterials(_materials);
            for (int slot = 0; slot < _materials.Count; slot++)
            {
                renderer.GetPropertyBlock(_block, slot);
                if (levels == null)
                {
                    _block.SetFloat(CountId, 0f);
                }
                else
                {
                    _block.SetFloat(CountId, CapsuleCount);
                    _block.SetMatrixArray(BonesId, _bones);
                    _block.SetVectorArray(EndsId, _boneEnds);
                    _block.SetVectorArray(LevelsId, levels);
                }

                renderer.SetPropertyBlock(_block, slot);
            }
        }
    }
}
