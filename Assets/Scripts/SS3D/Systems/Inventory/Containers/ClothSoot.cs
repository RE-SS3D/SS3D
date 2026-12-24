using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Fire soot on a garment, one level per body zone, kept by the item so it stays when the garment comes off. The
    /// wearer's CharacterSoot (Health) builds it on the server and draws it on the worn meshes; this draws it on the
    /// folded garment lying in the world, as one level over the whole item.
    /// <para>
    /// The item also keeps the blood of any gib that sprayed it while worn (<see cref="Blood"/>), on this machine only
    /// like the rest of a gib's look: the wearer's CharacterSootView writes it and draws it on whoever wears the garment
    /// next, and this shows it on the folded garment as blotches all over (<see cref="ClientShowFoldedBlood"/>).
    /// </para>
    /// <para>
    /// What its wearer trod in is synced the same way (<see cref="Soles"/>, from BodySoles in Cleaning) and stays on the
    /// shoes when they come off.
    /// </para>
    /// </summary>
    public sealed class ClothSoot : NetworkBehaviour
    {
        /// <summary>Levels packed one byte each, zone 0 in the lowest byte; room for eight zones.</summary>
        public const int MaxZones = 8;

        private static readonly int CountId = Shader.PropertyToID("_SS3DSootCount");
        private static readonly int BonesId = Shader.PropertyToID("_SS3DSootBones");
        private static readonly int EndsId = Shader.PropertyToID("_SS3DSootBoneEnds");
        private static readonly int LevelsId = Shader.PropertyToID("_SS3DSootLevels");
        private static readonly int BloodId = Shader.PropertyToID("_SS3DBlood");
        private static readonly int SoleCountId = Shader.PropertyToID("_SS3DSoleCount");
        private static readonly int SoleFramesId = Shader.PropertyToID("_SS3DSoleFrames");
        private static readonly int SoleDirtId = Shader.PropertyToID("_SS3DSoleDirt");

        // The shader reads sixteen capsules; one at the item's origin covers all of it.
        private static readonly Matrix4x4[] Frames = new Matrix4x4[16];
        private static readonly Vector4[] Ends = new Vector4[16];
        private static readonly Vector4[] Levels = new Vector4[2];
        private static readonly Matrix4x4[] SoleFrames = new Matrix4x4[2];
        private static readonly Vector4[] SoleDirt = new Vector4[2];

        private readonly SyncVar<ulong> _packed = new(new SyncTypeSettings(0.5f));
        private readonly SyncVar<ulong> _soles = new(new SyncTypeSettings(0.2f));
        private readonly List<Renderer> _renderers = new();
        private readonly List<Material> _materials = new();
        private MaterialPropertyBlock _block;
        private float[] _serverLevels;
        private bool _drawn;
        private Vector4[] _blood;
        private float _foldedBlood;

        /// <summary>The synced levels, one byte per zone.</summary>
        public ulong Packed => _packed.Value;

        /// <summary>
        /// The synced dirt on the soles: the left one's in the low half, the right one's in the high, each an sRGB colour with
        /// how dirty it is in alpha (<see cref="SoleColour"/>).
        /// </summary>
        public ulong Soles => _soles.Value;

        /// <summary>Server: publishes the dirt on the soles.</summary>
        public void ServerPublishSoles(ulong soles)
        {
            if (IsServerInitialized && _soles.Value != soles)
                _soles.Value = soles;
        }

        /// <summary>One sole's dirt out of <paramref name="soles"/>: a linear colour, and how dirty it is (0..1) in w.</summary>
        public static Vector4 SoleColour(ulong soles, bool isLeft)
        {
            uint dirt = (uint)(isLeft ? soles : soles >> 32);
            Color colour = new Color32((byte)dirt, (byte)(dirt >> 8), (byte)(dirt >> 16), (byte)(dirt >> 24));
            return colour.linear;
        }

        /// <summary>Server: the unrounded levels the wearer adds to (a slow char adds less than a byte step at a time).</summary>
        public float[] ServerLevels => _serverLevels ??= new float[MaxZones];

        /// <summary>Server: publishes the rounded levels.</summary>
        public void ServerPublish(ulong packed)
        {
            if (IsServerInitialized && _packed.Value != packed)
                _packed.Value = packed;
        }

        /// <summary>Server: washes the soot off (cleaner foam).</summary>
        public void ServerWash()
        {
            if (_serverLevels != null)
                System.Array.Clear(_serverLevels, 0, _serverLevels.Length);

            ServerPublish(0UL);
        }

        /// <summary>
        /// Client: forgets the gib blood on it. What the folded garment shows is in its renderers' property blocks, which
        /// GibSpatter washes as any item's.
        /// </summary>
        public void ClientForgetBlood()
        {
            _blood = null;
            _foldedBlood = 0f;
        }

        /// <summary>
        /// Client: the gib blood this garment caught while worn, for each of the wearer's bone capsules (bursts in the
        /// capsule's bone frame, the layout of <c>_SS3DCharacterBlood</c>); null while it has none.
        /// </summary>
        public Vector4[] Blood => _blood;

        /// <summary>Client: <see cref="Blood"/>, made with <paramref name="length"/> empty slots if the garment has none yet.</summary>
        public Vector4[] ClientBloodSlots(int length) => _blood ??= new Vector4[length];

        /// <summary>
        /// Client: shows <paramref name="level"/> (0..1) of blood all over the folded garment, if that is more than it
        /// shows. It goes through the station shader's part blood (<c>_SS3DBlood</c>), keeping any burst a gib sprayed on
        /// the garment where it lay.
        /// </summary>
        public void ClientShowFoldedBlood(float level)
        {
            if (level <= _foldedBlood)
                return;

            _foldedBlood = level;
            _block ??= new MaterialPropertyBlock();
            if (_renderers.Count == 0)
                GetComponentsInChildren(true, _renderers);

            float seed = ObjectId % 97 * 1.37f;
            foreach (Renderer renderer in _renderers)
            {
                if (renderer == null)
                    continue;

                renderer.GetSharedMaterials(_materials);
                for (int slot = 0; slot < _materials.Count; slot++)
                {
                    renderer.GetPropertyBlock(_block, slot);
                    Vector4 blood = _block.GetVector(BloodId);
                    blood.x = Mathf.Max(blood.x, level);
                    if (blood.y == 0f)
                        blood.y = seed;

                    _block.SetVector(BloodId, blood);
                    renderer.SetPropertyBlock(_block, slot);
                }
            }
        }

        /// <summary>A zone's level from <paramref name="packed"/>, 0..1.</summary>
        public static float Level(ulong packed, int zone) => ((packed >> (zone * 8)) & 0xFFUL) / 255f;

        private void Awake()
        {
            _packed.OnChange += (_, _, _) => enabled = true;
            _soles.OnChange += (_, _, _) => enabled = true;
        }

        // Late in the frame so a thrown or carried garment's pattern stays on it; off while there is nothing on it.
        private void LateUpdate()
        {
            if (_soles.Value != 0UL)
                DrawFoldedSoles();

            ulong packed = _packed.Value;
            if (packed == 0UL)
            {
                if (_drawn)
                    DrawFolded(0f);
                enabled = _soles.Value != 0UL;
                return;
            }

            float sum = 0f;
            int zones = 0;
            for (int zone = 0; zone < MaxZones; zone++)
            {
                float level = Level(packed, zone);
                if (level > 0f)
                {
                    sum += level;
                    zones++;
                }
            }

            DrawFolded(zones > 0 ? sum / zones : 0f);
        }

        // Shoes lying about: their soles are the bottom of their mesh, and both show the dirtier one's dirt.
        private void DrawFoldedSoles()
        {
            _block ??= new MaterialPropertyBlock();
            if (_renderers.Count == 0)
                GetComponentsInChildren(true, _renderers);

            Vector4 left = SoleColour(_soles.Value, true);
            Vector4 right = SoleColour(_soles.Value, false);
            SoleDirt[0] = left.w >= right.w ? left : right;
            foreach (Renderer renderer in _renderers)
            {
                if (renderer == null || !renderer.isVisible)
                    continue;

                Transform part = renderer.transform;
                Vector3 bottom = renderer.localBounds.center;
                bottom.y = renderer.localBounds.min.y;
                SoleFrames[0] = Matrix4x4.TRS(part.TransformPoint(bottom), part.rotation, Vector3.one).inverse;
                renderer.GetSharedMaterials(_materials);
                for (int slot = 0; slot < _materials.Count; slot++)
                {
                    renderer.GetPropertyBlock(_block, slot);
                    _block.SetFloat(SoleCountId, 1f);
                    _block.SetMatrixArray(SoleFramesId, SoleFrames);
                    _block.SetVectorArray(SoleDirtId, SoleDirt);
                    renderer.SetPropertyBlock(_block, slot);
                }
            }
        }

        private void DrawFolded(float level)
        {
            _block ??= new MaterialPropertyBlock();
            if (_renderers.Count == 0)
                GetComponentsInChildren(true, _renderers);

            Frames[0] = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one).inverse;
            Ends[0] = Vector4.zero;
            Levels[0] = new Vector4(level, 0f, 0f, 0f);
            foreach (Renderer renderer in _renderers)
            {
                // A worn garment is hidden; the body's renderers show its soot instead.
                if (renderer == null || (level > 0f && !renderer.isVisible))
                    continue;

                renderer.GetSharedMaterials(_materials);
                for (int slot = 0; slot < _materials.Count; slot++)
                {
                    renderer.GetPropertyBlock(_block, slot);
                    _block.SetFloat(CountId, level > 0f ? 1f : 0f);
                    if (level > 0f)
                    {
                        _block.SetMatrixArray(BonesId, Frames);
                        _block.SetVectorArray(EndsId, Ends);
                        _block.SetVectorArray(LevelsId, Levels);
                    }

                    renderer.SetPropertyBlock(_block, slot);
                }
            }

            _drawn = level > 0f;
        }
    }
}
