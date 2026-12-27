#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using SS3D.Systems.Combat.Interactions;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Random = UnityEngine.Random;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// The dent a bullet leaves: a smooth mesh turned from the gun's cross section (<see cref="ShotEffects.DentProfile"/>), a torn
    /// rim standing out of the surface round the hole, leaning toward where the shot came from. It is placed once, on the surface
    /// as drawn (<see cref="BulletHoleSurface"/>), and takes that surface's colour, so it needs no material of the surface's
    /// (<c>Resources/Combat/BulletDent.shader</c>). It is a child of the hole's decal, so it goes when that is trimmed or cleared.
    /// </summary>
    public static class BulletHoleDent
    {
        private const string ShaderPath = "Combat/BulletDent";

        private const int Rings = 18;
        private const int Segments = 40;

        /// <summary>Slightly different out-of-round copies, so a burst does not stamp one shape.</summary>
        private const int Variants = 4;

        /// <summary>The painted hole's width, in widths of the flat hole it replaces.</summary>
        private const float PaintedHole = 0.7f;

        /// <summary>The furthest the rim leans off the surface's normal, in degrees, however flat the shot came in.</summary>
        private const float MaxLean = 55f;

        /// <summary>The most a slanting hit stretches the dent along the shot.</summary>
        private const float MaxStretch = 1.3f;

        /// <summary>The foot stands this far off the surface, in metres, to be drawn over it.</summary>
        private const float Lift = 0.003f;

        private static readonly int MaskId = Shader.PropertyToID("_Mask");
        private static readonly int StrengthId = Shader.PropertyToID("_Strength");
        private static readonly int HoleShareId = Shader.PropertyToID("_HoleShare");
        private static readonly int HoleTurnId = Shader.PropertyToID("_HoleTurn");
        private static readonly int LeanId = Shader.PropertyToID("_Lean");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int HotId = Shader.PropertyToID("_Hot");
        private static readonly int SrcBlendId = Shader.PropertyToID("_SrcBlend");
        private static readonly int DstBlendId = Shader.PropertyToID("_DstBlend");
        private static readonly Dictionary<(int Shape, int Variant), Mesh> Meshes = new();
        private static Material Shade;
        private static Material Heat;

        /// <summary>
        /// Replaces <paramref name="flat"/>, the hole decal of a hit at <paramref name="point"/>, with a dent once the surface is
        /// found. <paramref name="shot"/> is the way the bullet flew; <paramref name="mask"/> is the hole's shape,
        /// <paramref name="holeSize"/> metres across, whose decal reaches <paramref name="depth"/> metres in. The flat hole stays
        /// where no dent can be made. <paramref name="rides"/> is the moving object the decal is a child of, or null.
        /// </summary>
        public static void Attach(DecalProjector flat, Texture mask, float holeSize, float depth, Vector3 point, Vector3 normal,
            Vector3 shot, ShotEffects look, Transform rides = null)
        {
            // The surface is found where it is now and told of some frames later, when a flying tank has moved on.
            Matrix4x4 asShot = flat.transform.worldToLocalMatrix;

            // Look for the surface along the bullet's path, unless it only grazed.
            Vector3 way = Vector3.Dot(shot, -normal) > 0.5f ? shot : -normal;
            BulletHoleSurface.Find(point, normal, way, rides, (found, at, facing) =>
            {
                // The hole may have been trimmed or the gun despawned meanwhile.
                if (flat == null || look == null)
                {
                    return;
                }

                if (found && mask != null && LoadMaterials())
                {
                    Matrix4x4 moved = flat.transform.localToWorldMatrix * asShot;
                    Stand(flat.transform, mask, holeSize, moved.MultiplyPoint3x4(at), moved.MultiplyVector(facing).normalized,
                        moved.MultiplyVector(shot).normalized, look);
                    // The dent paints the hole inside its rim: the flat decal under it would show past it.
                    flat.enabled = false;
                }
                else if (look.HotHoles)
                {
                    BulletHoleGlow.Attach(flat.transform, mask, holeSize, depth, look);
                }
            });
        }

        private static void Stand(Transform decal, Texture mask, float holeSize, Vector3 at, Vector3 facing, Vector3 shot,
            ShotEffects look)
        {
            Vector3 back = -shot;
            float incidence = Mathf.Min(Vector3.Angle(facing, back), 85f);
            Vector3 along = Vector3.ProjectOnPlane(back, facing);
            if (along.sqrMagnitude < 0.003f)
            {
                // Square on: any way round.
                Vector3 across = Vector3.Cross(facing, Mathf.Abs(facing.y) < 0.9f ? Vector3.up : Vector3.right);
                along = Quaternion.AngleAxis(Random.Range(0f, 360f), facing) * across;
            }

            along.Normalize();
            float size = holeSize * look.DentSize;
            float stretch = Mathf.Lerp(1f, Mathf.Min(1f / Mathf.Cos(incidence * Mathf.Deg2Rad), MaxStretch), look.DentLean);
            float width = size * stretch;
            float lean = Mathf.Tan(Mathf.Min(incidence, MaxLean) * look.DentLean * Mathf.Deg2Rad) * look.DentHeight / width;

            GameObject host = new("Dent");
            host.transform.SetParent(decal, false);
            // Local X along the surface toward the shooter, local -Z out of the surface.
            host.transform.SetPositionAndRotation(at + (facing * Lift),
                Quaternion.LookRotation(-facing, Vector3.Cross(-facing, along)));
            host.transform.localScale = new Vector3(width, size, look.DentHeight);
            host.AddComponent<MeshFilter>().sharedMesh = MeshFor(look.DentProfile, Random.Range(0, Variants));
            MeshRenderer renderer = host.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            float turn = Random.Range(0f, Mathf.PI * 2f);
            MaterialPropertyBlock block = new();
            block.SetTexture(MaskId, mask);
            block.SetFloat(StrengthId, look.Dent);
            block.SetFloat(HoleShareId, PaintedHole / look.DentSize);
            block.SetVector(HoleTurnId, new Vector4(Mathf.Cos(turn), Mathf.Sin(turn), 0f, 0f));
            block.SetFloat(LeanId, lean);
            block.SetColor(ColorId, look.HotColor);
            renderer.SetPropertyBlock(block);

            if (look.HotHoles)
            {
                renderer.sharedMaterials = new[] { Shade, Heat };
                BulletHoleGlow.Drive(renderer, block, look.CoolSeconds, new[] { Shade });
            }
            else
            {
                renderer.sharedMaterial = Shade;
            }
        }

        private static bool LoadMaterials()
        {
            if (Shade != null && Heat != null)
            {
                return true;
            }

            Shader shader = Resources.Load<Shader>(ShaderPath);
            if (shader == null)
            {
                return false;
            }

            // The shader's own defaults are the shading.
            Shade = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            Heat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave, renderQueue = (int)RenderQueue.Transparent - 10 };
            Heat.SetFloat(HotId, 1f);
            Heat.SetFloat(SrcBlendId, (float)BlendMode.SrcAlpha);
            Heat.SetFloat(DstBlendId, (float)BlendMode.OneMinusSrcAlpha);
            // The shading has already written the dent's depth.
            Heat.SetShaderPassEnabled("SRPDefaultUnlit", false);
            return true;
        }

        private static Mesh MeshFor(AnimationCurve profile, int variant)
        {
            int shape = 17;
            foreach (Keyframe key in profile.keys)
            {
                shape = HashCode.Combine(shape, key.time, key.value, key.inTangent, key.outTangent);
            }

            if (!Meshes.TryGetValue((shape, variant), out Mesh mesh) || mesh == null)
            {
                mesh = Turn(profile, variant);
                Meshes[(shape, variant)] = mesh;
            }

            return mesh;
        }

        /// <summary>
        /// The profile turned about the hole's middle: one unit across, with heights in rim heights along -Z (out of the
        /// surface). The transform's scale gives it its size and height.
        /// </summary>
        private static Mesh Turn(AnimationCurve profile, int variant)
        {
            Vector3[] vertices = new Vector3[1 + (Rings * Segments)];
            vertices[0] = new Vector3(0f, 0f, -profile.Evaluate(0f));
            float twist = (variant * 1.7f) + 0.4f;
            for (int ring = 1; ring <= Rings; ring++)
            {
                float out01 = ring / (float)Rings;
                for (int segment = 0; segment < Segments; segment++)
                {
                    float angle = segment * (Mathf.PI * 2f / Segments);
                    // A little out of round, and the rim a little higher on one side: torn metal, not a stamped part.
                    float reach = out01 * 0.5f * (1f + (0.025f * Mathf.Sin((angle * 3f) + twist))
                        + (0.012f * Mathf.Sin((angle * 5f) + (twist * 2.3f))));
                    float height = profile.Evaluate(out01)
                        * (1f + (0.15f * Mathf.Sin((angle * 2f) + (twist * 4.1f))));

                    vertices[Index(ring, segment)] = new Vector3(Mathf.Cos(angle) * reach, Mathf.Sin(angle) * reach, -height);
                }
            }

            // Outer rings first.
            List<int> triangles = new(Rings * Segments * 6);
            for (int ring = Rings; ring > 1; ring--)
            {
                for (int segment = 0; segment < Segments; segment++)
                {
                    int next = (segment + 1) % Segments;
                    triangles.Add(Index(ring, segment));
                    triangles.Add(Index(ring - 1, segment));
                    triangles.Add(Index(ring - 1, next));
                    triangles.Add(Index(ring, segment));
                    triangles.Add(Index(ring - 1, next));
                    triangles.Add(Index(ring, next));
                }
            }

            for (int segment = 0; segment < Segments; segment++)
            {
                triangles.Add(Index(1, segment));
                triangles.Add(0);
                triangles.Add(Index(1, (segment + 1) % Segments));
            }

            Mesh mesh = new() { name = "BulletDent", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            // Room for the lean the shader adds along X.
            mesh.bounds = new Bounds(new Vector3(0f, 0f, -0.6f), new Vector3(4f, 1.2f, 1.6f));
            return mesh;
        }

        private static int Index(int ring, int segment) => 1 + ((ring - 1) * Segments) + segment;
    }
}
