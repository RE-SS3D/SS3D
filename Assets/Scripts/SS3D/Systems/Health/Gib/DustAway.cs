using System.Collections.Generic;
using Coimbra;
using FishNet.Object;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// A dusted person turning to ash on each machine (<see cref="HumanDusting"/>), and their skeleton left standing in it
    /// (<see cref="HumanSkeleton"/>): everything drawn of them, clothes and what they held too, is copied as it stood, once,
    /// with as many loose flakes lying on it, and <c>SS3D/Station Dust Away</c> crumbles the copies from the head to the feet
    /// and carries the flakes off. The GPU does the moving; a frame costs two draws for each thing they wore, for under three
    /// seconds, and then it takes itself away. Purely a look: a player who joins later sees only the skeleton.
    /// </summary>
    [AddComponentMenu("")]
    internal sealed class DustAway : MonoBehaviour
    {
        // Seen through, like a visor: it would turn solid as ash.
        private const int FirstSeenThroughQueue = 3000;

        private static readonly int TextureId = Shader.PropertyToID("_MainTex");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int UrpTextureId = Shader.PropertyToID("_BaseMap");
        private static readonly int UrpColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int MiddleId = Shader.PropertyToID("_DustMiddle");
        private static readonly int HeadId = Shader.PropertyToID("_DustHead");
        private static readonly int AxisId = Shader.PropertyToID("_DustAxis");
        private static readonly int TimesId = Shader.PropertyToID("_Dust");
        private static readonly int WindId = Shader.PropertyToID("_DustWind");
        private static readonly int FlakeId = Shader.PropertyToID("_DustFlake");

        private readonly List<Mesh> _made = new();
        private readonly List<Part> _parts = new();
        private MaterialPropertyBlock _look;
        private DustCatalog _catalog;
        private Mesh _flakes;
        private Transform _bones;
        private Vector3 _bonesWere;
        private Vector3 _middle;
        private Vector3 _moved;
        private Bounds _reach;
        private float _started;
        private float _seed;

        /// <summary>One thing drawn of them with one material.</summary>
        private readonly struct Part
        {
            public Part(Mesh mesh, Matrix4x4 place, int subMesh, Texture texture, Color color)
            {
                Mesh = mesh;
                Place = place;
                SubMesh = subMesh;
                Texture = texture;
                Color = color;
            }

            public Mesh Mesh { get; }

            public Matrix4x4 Place { get; }

            public int SubMesh { get; }

            public Texture Texture { get; }

            public Color Color { get; }
        }

        /// <summary>
        /// Turns <paramref name="body"/> to ash where it stands and hides it. Call it while the body still wears what it wore.
        /// </summary>
        /// <param name="skeleton">What is left standing in it: the ash keeps to it until it drops. May be null.</param>
        public static void Show(NetworkObject body, HumanSkeleton skeleton, int seed)
        {
            DustCatalog catalog = GibVfxCatalog.Instance != null ? GibVfxCatalog.Instance.Dust : null;
            if (catalog != null && catalog.Dust != null && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                new GameObject("Dust Away").AddComponent<DustAway>().Begin(catalog, body.gameObject, skeleton, seed);
            }

            GibRemains.Hide(body.gameObject);
        }

        private void LateUpdate()
        {
            float seconds = Time.time - _started;
            if (seconds > _catalog.CrumbleSeconds + _catalog.FlakeSeconds)
            {
                gameObject.Dispose(true);
                return;
            }

            // A person seen running is a little behind where the server had them, and their bones stand where it did.
            if (_bones != null && seconds < _catalog.StandSeconds)
            {
                _moved = _bones.position - _bonesWere;
            }

            Draw(seconds);
        }

        private void OnDestroy()
        {
            _made.ForEach(Destroy);
        }

        private void Begin(DustCatalog catalog, GameObject body, HumanSkeleton skeleton, int seed)
        {
            System.Random random = new(seed);
            _catalog = catalog;
            _look = new MaterialPropertyBlock();
            _started = Time.time;
            _seed = (float)random.NextDouble() * 50f;
            Vector3 drift = Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f) * Vector3.forward * catalog.Drift.x
                            + Vector3.up * catalog.Drift.y;

            IReadOnlyDictionary<string, Transform> bones = HumanGibbing.Skeleton(body);
            _bones = skeleton != null ? skeleton.Hips : null;
            _bonesWere = bones.TryGetValue("hips", out Transform hips) ? hips.position : body.transform.position;
            _reach = Copy(body);
            _middle = _reach.center;
            _flakes = DustFlakes.Build(_parts.ConvertAll(part => (part.Mesh, part.Place, part.SubMesh)), catalog, random, out List<Vector3> skin);
            _made.Add(_flakes);
            _look.SetVector(AxisId, Along(bones, skin, out Vector4 head));
            _look.SetVector(HeadId, head);
            _look.SetVector(WindId, drift);
            _reach.Expand(4f);
        }

        private void Draw(float seconds)
        {
            _look.SetVector(MiddleId, _middle + _moved);
            _look.SetVector(TimesId, new Vector4(seconds, _catalog.CrumbleSeconds, _seed, _catalog.FlakeSeconds));
            RenderParams render = new(_catalog.Dust)
            {
                matProps = _look,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = true,
                worldBounds = new Bounds(_reach.center + _moved, _reach.size),
            };

            Matrix4x4 moved = Matrix4x4.Translate(_moved);
            for (int i = 0; i < _parts.Count; i++)
            {
                Part part = _parts[i];
                _look.SetTexture(TextureId, part.Texture);
                _look.SetColor(ColorId, part.Color);
                if (seconds < _catalog.CrumbleSeconds)
                {
                    _look.SetFloat(FlakeId, 0f);
                    Graphics.RenderMesh(render, part.Mesh, part.SubMesh, moved * part.Place);
                }

                if (_flakes.GetIndexCount(i) > 0)
                {
                    _look.SetFloat(FlakeId, 1f);
                    Graphics.RenderMesh(render, _flakes, i, moved);
                }
            }
        }

        // Everything drawn of them, as it is drawn. Returns the box round it.
        private Bounds Copy(GameObject body)
        {
            Bounds whole = new(body.transform.position + Vector3.up * 0.9f, Vector3.one * 0.1f);
            foreach (Renderer renderer in body.GetComponentsInChildren<Renderer>())
            {
                // Hidden for any reason, out of this player's sight too: nothing of it was there to crumble.
                if (!renderer.enabled || renderer.forceRenderingOff)
                {
                    continue;
                }

                Mesh mesh = null;
                if (renderer is SkinnedMeshRenderer skin)
                {
                    // An empty slot of the body's clothes.
                    if (skin.sharedMesh == null)
                    {
                        continue;
                    }

                    mesh = new Mesh { name = "Dust Away", hideFlags = HideFlags.HideAndDontSave };
                    skin.BakeMesh(mesh, true);
                    _made.Add(mesh);
                }
                else if (renderer is MeshRenderer && renderer.TryGetComponent(out MeshFilter filter))
                {
                    mesh = filter.sharedMesh;
                }

                if (mesh != null && AddParts(renderer, mesh))
                {
                    whole.Encapsulate(renderer.bounds);
                }
            }

            return whole;
        }

        private bool AddParts(Renderer renderer, Mesh mesh)
        {
            bool any = false;
            Material[] materials = renderer.sharedMaterials;
            MaterialPropertyBlock whole = new();
            MaterialPropertyBlock slot = new();
            renderer.GetPropertyBlock(whole);
            for (int i = 0; i < Mathf.Min(mesh.subMeshCount, materials.Length); i++)
            {
                Material material = materials[i];
                if (material == null || material.renderQueue >= FirstSeenThroughQueue)
                {
                    continue;
                }

                renderer.GetPropertyBlock(slot, i);
                Texture texture = TextureOf(material, slot, whole, TextureId);
                if (texture == null)
                {
                    texture = TextureOf(material, slot, whole, UrpTextureId);
                }

                Color color = ColorOf(material, slot, whole, ColorId) ?? ColorOf(material, slot, whole, UrpColorId) ?? Color.white;
                _parts.Add(new Part(mesh, renderer.localToWorldMatrix, i, texture != null ? texture : Texture2D.whiteTexture, color));
                any = true;
            }

            return any;
        }

        // A slot's own block hides the renderer's, which hides the material.
        private static Texture TextureOf(Material material, MaterialPropertyBlock slot, MaterialPropertyBlock whole, int id) =>
            slot.HasTexture(id) ? slot.GetTexture(id)
            : slot.isEmpty && whole.HasTexture(id) ? whole.GetTexture(id)
            : material.HasTexture(id) ? material.GetTexture(id) : null;

        private static Color? ColorOf(Material material, MaterialPropertyBlock slot, MaterialPropertyBlock whole, int id) =>
            slot.HasColor(id) ? slot.GetColor(id)
            : slot.isEmpty && whole.HasColor(id) ? whole.GetColor(id)
            : material.HasColor(id) ? material.GetColor(id) : null;

        // From the head to the feet, however they stand or lie; where on that way they begin, and 1 over how far it is.
        private Vector3 Along(IReadOnlyDictionary<string, Transform> bones, List<Vector3> skin, out Vector4 head)
        {
            Vector3 axis = Vector3.down;
            if (bones.TryGetValue("head", out Transform top) && bones.TryGetValue("foot_l", out Transform left)
                && bones.TryGetValue("foot_r", out Transform right))
            {
                Vector3 way = (left.position + right.position) * 0.5f - top.position;
                axis = way.sqrMagnitude > 0.01f ? way.normalized : axis;
            }

            float first = float.MaxValue;
            float last = float.MinValue;
            foreach (Vector3 point in skin)
            {
                float at = Vector3.Dot(point - _middle, axis);
                first = Mathf.Min(first, at);
                last = Mathf.Max(last, at);
            }

            if (skin.Count == 0)
            {
                first = -1f;
                last = 1f;
            }

            Vector3 start = axis * first;
            head = new Vector4(start.x, start.y, start.z, 1f / Mathf.Max(last - first, 0.1f));
            return axis;
        }
    }
}
