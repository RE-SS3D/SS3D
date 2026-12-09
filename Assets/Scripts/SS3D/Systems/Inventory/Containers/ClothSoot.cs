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
    /// </summary>
    public sealed class ClothSoot : NetworkBehaviour
    {
        /// <summary>Levels packed one byte each, zone 0 in the lowest byte; room for eight zones.</summary>
        public const int MaxZones = 8;

        private static readonly int CountId = Shader.PropertyToID("_SS3DSootCount");
        private static readonly int BonesId = Shader.PropertyToID("_SS3DSootBones");
        private static readonly int EndsId = Shader.PropertyToID("_SS3DSootBoneEnds");
        private static readonly int LevelsId = Shader.PropertyToID("_SS3DSootLevels");

        // The shader reads sixteen capsules; one at the item's origin covers all of it.
        private static readonly Matrix4x4[] Frames = new Matrix4x4[16];
        private static readonly Vector4[] Ends = new Vector4[16];
        private static readonly Vector4[] Levels = new Vector4[2];

        private readonly SyncVar<ulong> _packed = new(new SyncTypeSettings(0.5f));
        private readonly List<Renderer> _renderers = new();
        private readonly List<Material> _materials = new();
        private MaterialPropertyBlock _block;
        private float[] _serverLevels;
        private bool _drawn;

        /// <summary>The synced levels, one byte per zone.</summary>
        public ulong Packed => _packed.Value;

        /// <summary>Server: the unrounded levels the wearer adds to (a slow char adds less than a byte step at a time).</summary>
        public float[] ServerLevels => _serverLevels ??= new float[MaxZones];

        /// <summary>Server: publishes the rounded levels.</summary>
        public void ServerPublish(ulong packed)
        {
            if (IsServerInitialized && _packed.Value != packed)
                _packed.Value = packed;
        }

        /// <summary>A zone's level from <paramref name="packed"/>, 0..1.</summary>
        public static float Level(ulong packed, int zone) => ((packed >> (zone * 8)) & 0xFFUL) / 255f;

        // Late in the frame so a thrown or carried garment's pattern stays on it; only while sooted.
        private void LateUpdate()
        {
            ulong packed = _packed.Value;
            if (packed == 0UL)
            {
                if (_drawn)
                    DrawFolded(0f);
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
