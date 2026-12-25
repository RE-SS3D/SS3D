using System.Collections.Generic;
using System.Runtime.CompilerServices;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Client: draws a person's soot (<see cref="CharacterSoot"/>), their limb damage (<see cref="LimbDamageLook"/>) and a
    /// gib's blood on them (<see cref="AddBurst"/>) through the station shader (<c>Station_CharacterSoot</c> in
    /// <c>StationScorch.hlsl</c>, <c>Station_CharacterWound</c> in <c>StationWounds.hlsl</c>, <c>Station_CharacterBlood</c>
    /// in <c>StationBlood.hlsl</c>). A worn jumpsuit is one mesh over five zones and the meshes can't be read on the CPU,
    /// so the shader finds each pixel's zone itself: this sends sixteen bone capsules (a rigid bone frame and the
    /// capsule's end in it, with its zone), the eight-zone soot and damage levels and the bursts each capsule caught, for
    /// each renderer. All are laid out in the nearest bone's frame, so they move with the limb. It sends them again when a
    /// bone has moved enough to show or the look changed, so people standing about cost little.
    /// </summary>
    public sealed class CharacterSootView
    {
        private const int CapsuleCount = 16;

        // Bursts each capsule keeps (_SS3DCharacterBlood holds CapsuleCount * BurstsPerCapsule).
        private const int BurstsPerCapsule = 2;

        // How far a bone may be from where the shader has it (metres; and the cosine of half of 2 degrees): under a pixel.
        private const float SentMetres = 0.004f;
        private const float SentTurn = 0.99985f;

        // Sent again after this many frames whatever happened, in case something replaced a renderer's property block.
        private const int ResendFrames = 30;

        private static readonly int CountId = Shader.PropertyToID("_SS3DSootCount");
        private static readonly int BonesId = Shader.PropertyToID("_SS3DSootBones");
        private static readonly int EndsId = Shader.PropertyToID("_SS3DSootBoneEnds");
        private static readonly int LevelsId = Shader.PropertyToID("_SS3DSootLevels");
        private static readonly int BloodId = Shader.PropertyToID("_SS3DCharacterBlood");
        private static readonly int StainsId = Shader.PropertyToID("_SS3DStainLevels");
        private static readonly int DamageId = Shader.PropertyToID("_SS3DDamage");
        private static readonly int DamageClothId = Shader.PropertyToID("_SS3DDamageCloth");

        // Zone levels for a renderer that shows blood or damage and no soot, bursts for one that shows no blood, and
        // damage for an unhurt body that is sooted or bloody.
        private static readonly Vector4[] NoSoot = new Vector4[2];
        private static readonly Vector4[] NoBlood = new Vector4[CapsuleCount * BurstsPerCapsule];
        private static readonly Vector4[] NoDamage = new Vector4[LimbDamageLook.Slots];

        /// <summary>The skin renderers that show the body's soot (organs, eyes and hair don't).</summary>
        private static readonly HashSet<string> BodyRendererNames = new()
        {
            "HumanHead", "Human Ear Right", "Human Ear Left", "HumanTorso", "HumanArmLeft", "HumanArmRight",
            "HumanLegLeft", "HumanLegRight", "Human Foot Right", "Human Foot Left", "HumanHandRight", "HumanHandLeft",
            "UnderwearTop", "UnderwearBottom", "Socks",
        };

        /// <summary>Body renderers that are cloth: damage scuffs and tears them as it would a garment.</summary>
        private static readonly HashSet<string> ClothBodyRendererNames = new() { "UnderwearTop", "UnderwearBottom", "Socks" };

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

        /// <summary>What a worn garment's renderer shows: its item's soot, its stains from wounds and a gib's blood.</summary>
        private struct GarmentMarks
        {
            public ClothSoot Cloth;
            public ulong Packed;
            public ulong Stains;
            public Vector4[] Blood;
        }

        private readonly Transform _root;
        private readonly Transform[] _starts = new Transform[CapsuleCount];
        private readonly Transform[] _ends = new Transform[CapsuleCount];
        private readonly Matrix4x4[] _bones = new Matrix4x4[CapsuleCount];
        private readonly Vector4[] _boneEnds = new Vector4[CapsuleCount];
        private readonly Vector3[] _startsNow = new Vector3[CapsuleCount];
        private readonly Quaternion[] _turnsNow = new Quaternion[CapsuleCount];
        private readonly Vector3[] _endsNow = new Vector3[CapsuleCount];
        private readonly Vector3[] _startsSent = new Vector3[CapsuleCount];
        private readonly Quaternion[] _turnsSent = new Quaternion[CapsuleCount];
        private readonly Vector3[] _endsSent = new Vector3[CapsuleCount];
        private readonly Vector4[] _bodyLevels = new Vector4[2];
        private readonly Vector4[] _garmentLevels = new Vector4[2];
        private readonly Vector4[] _garmentStains = new Vector4[2];
        private readonly Vector4[] _garmentDamage = new Vector4[LimbDamageLook.Slots];
        private readonly Vector4[] _blood = new Vector4[CapsuleCount * BurstsPerCapsule];
        private readonly Vector4[] _damage = new Vector4[LimbDamageLook.Slots];
        private readonly List<SkinnedMeshRenderer> _bodyRenderers = new();
        private readonly List<bool> _bodyRendererIsCloth = new();
        private readonly List<(SkinnedMeshRenderer Renderer, ClothType Type)> _garmentRenderers = new();
        private readonly GarmentMarks[] _garmentMarks;
        private readonly List<Material> _materials = new();
        private readonly MaterialPropertyBlock _block = new();
        private readonly HashSet<Renderer> _sooted = new();
        private readonly List<ClothSoot> _cloths = new();
        private readonly bool _rigFound;
        private bool _bloodied;
        private bool _resend;
        private int _sentLook;
        private int _framesSinceSent;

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
                {
                    _bodyRenderers.Add(renderer);
                    _bodyRendererIsCloth.Add(ClothBodyRendererNames.Contains(renderer.name));
                }
            }

            _garmentMarks = new GarmentMarks[_garmentRenderers.Count];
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

        /// <summary>Some capsule caught a gib's blood.</summary>
        public bool Bloodied => _bloodied;

        /// <summary>
        /// A gib's blood at <paramref name="centre"/>, reaching <paramref name="reach"/> metres. Each capsule it reaches
        /// keeps where it went off in the capsule's bone frame, as the body stands now, so the blood stays on the side of
        /// the limb that faced it. A capsule keeps two bursts; a third replaces the one that reached it least. The body
        /// keeps its own, and each garment shown on it keeps its own on its item (<see cref="ClothSoot.Blood"/>), so the
        /// blood goes with the garment to whoever wears it next, and shows on it folded.
        /// </summary>
        public void AddBurst(Vector3 centre, float reach, ClothesDisplayer clothes)
        {
            if (!_rigFound || reach <= 0f)
                return;

            // Once each: a pair of shoes shows on two renderers.
            _cloths.Clear();
            if (clothes != null)
            {
                foreach ((SkinnedMeshRenderer _, ClothType type) in _garmentRenderers)
                {
                    if (clothes.TryGetShownCloth(type, out Item item) && item.TryGetComponent(out ClothSoot cloth)
                        && !_cloths.Contains(cloth))
                        _cloths.Add(cloth);
                }
            }

            ReadBones();
            UpdateCapsules();
            _resend = true;
            float most = 0f;
            for (int i = 0; i < CapsuleCount; i++)
            {
                Vector3 local = _bones[i].MultiplyPoint3x4(centre);
                Vector4 burst = new(local.x, local.y, local.z, reach);
                float strength = Strength(burst, i);
                if (strength <= 0f)
                    continue;

                most = Mathf.Max(most, strength);
                _bloodied |= Record(_blood, i, burst, strength);
                foreach (ClothSoot cloth in _cloths)
                    Record(cloth.ClientBloodSlots(_blood.Length), i, burst, strength);
            }

            // Folded, a garment shows the burst all over, as much as its nearest limb caught (the shader's soak curve).
            if (most > 0f)
            {
                foreach (ClothSoot cloth in _cloths)
                    cloth.ClientShowFoldedBlood(most * Mathf.Sqrt(most));
            }

            _cloths.Clear();
        }

        /// <summary>Takes every burst off the body and off each garment shown on it (<see cref="AddBurst"/>).</summary>
        public void WashBlood(ClothesDisplayer clothes)
        {
            System.Array.Clear(_blood, 0, _blood.Length);
            _bloodied = false;
            _resend = true;
            foreach ((SkinnedMeshRenderer _, ClothType type) in _garmentRenderers)
            {
                if (clothes != null && clothes.TryGetShownCloth(type, out Item item))
                    GibSpatter.WashItem(item);
            }
        }

        /// <summary>Takes the bursts off the skin of both hands, up to the wrists.</summary>
        public void WashHands()
        {
            _bloodied = false;
            for (int i = 0; i < _blood.Length; i++)
            {
                if (Capsules[i / BurstsPerCapsule].Start is "hand_l" or "hand_r")
                    _blood[i] = Vector4.zero;

                _bloodied |= _blood[i].w > 0f;
            }

            _resend = true;
        }

        // Writes the burst into the capsule's slots over the one that reached it least, if this one reaches it more.
        private bool Record(Vector4[] slots, int capsule, Vector4 burst, float strength)
        {
            int first = capsule * BurstsPerCapsule;
            int weaker = first;
            for (int k = 1; k < BurstsPerCapsule; k++)
            {
                if (Strength(slots[first + k], capsule) < Strength(slots[weaker], capsule))
                    weaker = first + k;
            }

            if (strength <= Strength(slots[weaker], capsule))
                return false;

            slots[weaker] = burst;
            return true;
        }

        public void Draw(HealthSnapshot health, in HealthDebugDetail detail, ClothesDisplayer clothes)
        {
            if (!_rigFound)
                return;

            bool bodySooted = FillBodyLevels(health);
            bool hurt = LimbDamageLook.Fill(detail, _damage);
            bool anyGarmentMarked = false;
            for (int i = 0; i < _garmentRenderers.Count; i++)
            {
                ClothType type = _garmentRenderers[i].Type;
                if (clothes.TryGetShownCloth(type, out Item item) && item.TryGetComponent(out ClothSoot cloth))
                    _garmentMarks[i] = new GarmentMarks { Cloth = cloth, Packed = cloth.Packed, Stains = cloth.Stains, Blood = cloth.Blood };
                else if (!clothes.IsSweepingOff(type))
                    _garmentMarks[i] = default;

                // A helmet sweeping off keeps the marks it had: its item is gone, but it is still seen.
                anyGarmentMarked |= _garmentMarks[i].Packed != 0UL || _garmentMarks[i].Stains != 0UL || _garmentMarks[i].Blood != null;
            }

            if (!bodySooted && !anyGarmentMarked && !_bloodied && !hurt)
            {
                if (_sooted.Count > 0)
                    Clear();
                return;
            }

            // Off every camera (shadows included): the bones would only be read for nothing.
            if (!AnyVisible())
                return;

            ReadBones();
            int look = Look(bodySooted, hurt);
            if (!_resend && look == _sentLook && ++_framesSinceSent < ResendFrames && !BonesMoved())
                return;

            _resend = false;
            _sentLook = look;
            _framesSinceSent = 0;
            UpdateCapsules();
            System.Array.Copy(_startsNow, _startsSent, CapsuleCount);
            System.Array.Copy(_turnsNow, _turnsSent, CapsuleCount);
            System.Array.Copy(_endsNow, _endsSent, CapsuleCount);

            // An unsooted renderer still draws the capsules while it is bloody or hurt. A worn garment shows its wearer's
            // damage over the zones it covers, as scuffs, and as bloody tears only as far as it is stained there, so
            // washing takes those off.
            Vector4[] damage = hurt ? _damage : NoDamage;
            for (int i = 0; i < _bodyRenderers.Count; i++)
            {
                Vector4[] levels = bodySooted ? _bodyLevels : _bloodied || hurt ? NoSoot : null;
                Apply(_bodyRenderers[i], levels, _blood, NoSoot, damage, _bodyRendererIsCloth[i]);
            }

            for (int i = 0; i < _garmentRenderers.Count; i++)
            {
                ulong packed = _garmentMarks[i].Packed;
                Vector4[] blood = _garmentMarks[i].Blood;
                ulong stains = _garmentMarks[i].Stains;
                if (packed != 0UL)
                    FillLevels(_garmentLevels, packed);
                FillLevels(_garmentStains, stains);
                if (hurt)
                    FillGarmentDamage(stains);
                Vector4[] levels = packed != 0UL ? _garmentLevels : blood != null || hurt || stains != 0UL ? NoSoot : null;
                Apply(_garmentRenderers[i].Renderer, levels, blood ?? NoBlood, _garmentStains, hurt ? _garmentDamage : NoDamage, true);
            }
        }

        // How strongly a burst (in capsule's bone frame) reaches the capsule: 1 on it, 0 at its reach or with none.
        private float Strength(Vector4 burst, int capsule)
        {
            if (burst.w <= 0f)
                return 0f;

            Vector3 point = burst;
            Vector3 end = _boneEnds[capsule];
            float along = Mathf.Clamp01(Vector3.Dot(point, end) / Mathf.Max(end.sqrMagnitude, 1e-5f));
            return 1f - Mathf.Clamp01(Vector3.Distance(point, end * along) / burst.w);
        }

        /// <summary>Turns the soot off on every renderer.</summary>
        public void Clear()
        {
            _resend = true;
            foreach (SkinnedMeshRenderer renderer in _bodyRenderers)
                Apply(renderer, null, null, null, null, false);
            foreach ((SkinnedMeshRenderer renderer, ClothType _) in _garmentRenderers)
                Apply(renderer, null, null, null, null, true);
        }

        // Everything but the pose that decides what each renderer is sent: the soot, the damage, whose clothes and blood,
        // and what shows.
        private int Look(bool bodySooted, bool hurt)
        {
            int look = System.HashCode.Combine(bodySooted, _bloodied, _bodyLevels[0], _bodyLevels[1], hurt);
            if (hurt)
            {
                foreach (Vector4 zone in _damage)
                    look = System.HashCode.Combine(look, zone);
            }

            foreach (SkinnedMeshRenderer renderer in _bodyRenderers)
                look = System.HashCode.Combine(look, renderer != null && renderer.forceRenderingOff);

            for (int i = 0; i < _garmentRenderers.Count; i++)
            {
                GarmentMarks marks = _garmentMarks[i];
                SkinnedMeshRenderer renderer = _garmentRenderers[i].Renderer;
                look = System.HashCode.Combine(look, renderer != null && renderer.forceRenderingOff, RuntimeHelpers.GetHashCode(marks.Cloth),
                    marks.Packed, marks.Stains, RuntimeHelpers.GetHashCode(marks.Blood));
            }

            return look;
        }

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

        private static void FillLevels(Vector4[] levels, ulong packed)
        {
            for (int zone = 0; zone < 8; zone++)
                SetLevel(levels, zone, zone < HealthConstants.ZoneCount ? CharacterSootRules.Level(packed, zone) : 0f);
        }

        private void FillGarmentDamage(ulong stains)
        {
            for (int zone = 0; zone < _damage.Length; zone++)
            {
                Vector4 damage = _damage[zone];
                damage.y = Mathf.Min(damage.y, CharacterSootRules.Level(stains, zone));
                _garmentDamage[zone] = damage;
            }
        }

        private static void SetLevel(Vector4[] levels, int zone, float level)
        {
            Vector4 v = levels[zone / 4];
            v[zone % 4] = level;
            levels[zone / 4] = v;
        }

        private void ReadBones()
        {
            for (int i = 0; i < CapsuleCount; i++)
            {
                _starts[i].GetPositionAndRotation(out _startsNow[i], out _turnsNow[i]);
                _endsNow[i] = Capsules[i].End != null ? _ends[i].position : _startsNow[i] + (_root.up * Capsules[i].Up);
            }
        }

        private bool BonesMoved()
        {
            for (int i = 0; i < CapsuleCount; i++)
            {
                if ((_startsNow[i] - _startsSent[i]).sqrMagnitude > SentMetres * SentMetres
                    || (_endsNow[i] - _endsSent[i]).sqrMagnitude > SentMetres * SentMetres
                    || Mathf.Abs(Quaternion.Dot(_turnsNow[i], _turnsSent[i])) < SentTurn)
                    return true;
            }

            return false;
        }

        private void UpdateCapsules()
        {
            for (int i = 0; i < CapsuleCount; i++)
            {
                // Rigid: a scaled bone must not stretch the distances the shader compares or the pattern's size.
                Matrix4x4 worldToBone = Matrix4x4.TRS(_startsNow[i], _turnsNow[i], Vector3.one).inverse;
                Vector3 end = worldToBone.MultiplyPoint3x4(_endsNow[i]);
                _bones[i] = worldToBone;
                _boneEnds[i] = new Vector4(end.x, end.y, end.z, (float)Capsules[i].Zone);
            }
        }

        // Per material slot, read first: the style applier tints skin through the same slot blocks. A renderer that was
        // never sooted is left alone, so clean clothes on a burnt body cost nothing each frame.
        private void Apply(SkinnedMeshRenderer renderer, Vector4[] levels, Vector4[] blood, Vector4[] stains, Vector4[] damage, bool cloth)
        {
            if (renderer == null || (levels == null && !_sooted.Remove(renderer)))
                return;

            if (levels != null)
            {
                // Hidden (a body part under clothes, RendererHiding): it is brought up to date the frame it shows again.
                if (renderer.forceRenderingOff)
                    return;

                _sooted.Add(renderer);
            }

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
                    _block.SetVectorArray(BloodId, blood);
                    _block.SetVectorArray(StainsId, stains);
                    _block.SetVectorArray(DamageId, damage);
                    _block.SetFloat(DamageClothId, cloth ? 1f : 0f);
                }

                renderer.SetPropertyBlock(_block, slot);
            }
        }
    }
}
