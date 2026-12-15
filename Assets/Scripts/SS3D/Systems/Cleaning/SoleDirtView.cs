using System;
using System.Collections.Generic;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Client: draws the dirt on a body's soles, its shoes' or its bare feet's, through the station shader
    /// (<c>StationSoles.hlsl</c>). The shader colours what is within a few centimetres of the sole, so this sends it where
    /// each sole is. A clean body costs a look at its shoes a frame.
    /// </summary>
    internal sealed class SoleDirtView
    {
        private static readonly int CountId = Shader.PropertyToID("_SS3DSoleCount");
        private static readonly int FramesId = Shader.PropertyToID("_SS3DSoleFrames");
        private static readonly int DirtId = Shader.PropertyToID("_SS3DSoleDirt");

        // The rig's bones and the skin that shows on bare feet (Human.fbx).
        private static readonly string[] FootBones = { "foot_l", "foot_r" };
        private static readonly HashSet<string> BareNames = new() { "Human Foot Left", "Human Foot Right", "Socks" };

        private readonly Transform[] _feet = new Transform[2];
        private readonly Matrix4x4[] _solesInFeet = new Matrix4x4[2];
        private readonly Matrix4x4[] _frames = new Matrix4x4[2];
        private readonly Vector4[] _colours = new Vector4[2];
        private readonly List<SkinnedMeshRenderer> _bare = new();
        private readonly List<(SkinnedMeshRenderer Renderer, ClothType Type)> _worn = new();
        private readonly HashSet<Renderer> _dirty = new();
        private readonly List<Material> _materials = new();
        private readonly MaterialPropertyBlock _block = new();
        private bool _areFramesRead;

        /// <param name="root">The body, standing as its prefab has it: the soles are flat on the floor at its root.</param>
        public SoleDirtView(Transform root)
        {
            foreach (SkinnedMeshRenderer renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                FindFeet(renderer);
                if (renderer.TryGetComponent(out ClothedBodyPart part))
                {
                    if (part.Type is ClothType.ShoeLeft or ClothType.ShoeRight or ClothType.ExoSuit)
                    {
                        _worn.Add((renderer, part.Type));
                    }
                }
                else if (BareNames.Contains(renderer.name))
                {
                    _bare.Add(renderer);
                }
            }

            for (int side = 0; side < _feet.Length; side++)
            {
                if (_feet[side] == null)
                {
                    continue;
                }

                Vector3 ankle = _feet[side].position;
                Vector3 sole = ankle - root.up * Vector3.Dot(ankle - root.position, root.up);
                _solesInFeet[side] = Matrix4x4.TRS(sole, root.rotation, Vector3.one).inverse
                    * Matrix4x4.TRS(ankle, _feet[side].rotation, Vector3.one);
            }
        }

        /// <param name="feetDirt">The bare feet's dirt; shoes have their own (<see cref="ClothSoot.Soles"/>).</param>
        public void Draw(ulong feetDirt, ClothesDisplayer clothes)
        {
            if (_feet[0] == null || _feet[1] == null)
            {
                return;
            }

            _areFramesRead = false;
            foreach ((SkinnedMeshRenderer renderer, ClothType type) in _worn)
            {
                Show(renderer, clothes.TryGetShownCloth(type, out Item item) && item.TryGetComponent(out ClothSoot cloth) ? cloth.Soles : 0UL);
            }

            foreach (SkinnedMeshRenderer renderer in _bare)
            {
                Show(renderer, feetDirt);
            }
        }

        private void Show(SkinnedMeshRenderer renderer, ulong dirt)
        {
            if (renderer == null || (dirt == 0UL && !_dirty.Remove(renderer)))
            {
                return;
            }

            if (dirt != 0UL)
            {
                if (renderer.forceRenderingOff || !renderer.isVisible)
                {
                    return;
                }

                _dirty.Add(renderer);
                ReadFrames();
                _colours[0] = ClothSoot.SoleColour(dirt, true);
                _colours[1] = ClothSoot.SoleColour(dirt, false);
            }

            // Per material slot, read first: skin tint and soot are in the same blocks.
            renderer.GetSharedMaterials(_materials);
            for (int slot = 0; slot < _materials.Count; slot++)
            {
                renderer.GetPropertyBlock(_block, slot);
                _block.SetFloat(CountId, dirt != 0UL ? 2f : 0f);
                if (dirt != 0UL)
                {
                    _block.SetMatrixArray(FramesId, _frames);
                    _block.SetVectorArray(DirtId, _colours);
                }

                renderer.SetPropertyBlock(_block, slot);
            }
        }

        private void ReadFrames()
        {
            if (_areFramesRead)
            {
                return;
            }

            _areFramesRead = true;
            for (int side = 0; side < _feet.Length; side++)
            {
                _feet[side].GetPositionAndRotation(out Vector3 position, out Quaternion rotation);
                _frames[side] = _solesInFeet[side] * Matrix4x4.TRS(position, rotation, Vector3.one).inverse;
            }
        }

        private void FindFeet(SkinnedMeshRenderer renderer)
        {
            foreach (Transform bone in renderer.bones)
            {
                int side = bone != null ? Array.IndexOf(FootBones, bone.name) : -1;
                if (side >= 0)
                {
                    _feet[side] = bone;
                }
            }
        }
    }
}
