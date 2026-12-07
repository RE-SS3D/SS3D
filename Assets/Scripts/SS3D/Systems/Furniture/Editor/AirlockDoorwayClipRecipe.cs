#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Furniture.Editor
{
    /// <summary>
    /// Every airlock gets a <see cref="DoorwayClip"/> over its doorway, and its leaves move onto the <c>*Doorway</c>
    /// copies of their materials, so a leaf vanishes at the doorway's edge instead of showing through whatever stands
    /// beside the door or under it.
    /// <list type="bullet">
    /// <item>Sliding airlocks (a door tile whose prefab has <c>LeftDoor</c> and <c>RightDoor</c> leaves: each skin's single
    /// and double door, solid and glass): the box covers the door's tiles across the slide (the tile's
    /// <see cref="TileObjectSo.width"/>).</item>
    /// <item>Skinned airlocks (<see cref="SkinnedDoors"/>): the box is the shut leaves' bounds. The external airlock's model
    /// is all door and sinks into the floor. The secure airlocks' model is the frame and four leaves that fold into it,
    /// so this writes <c>&lt;Prefab&gt;Meshes.asset</c>: the FBX mesh with the leaves' triangles in its own slots and the
    /// frame's in slots after them, on the plain materials. That mesh is also bound where the door stands: the FBX binds
    /// the rig 12 m along x from where the door's clips pose it, which drew the door 12 m off its tile.</item>
    /// </list>
    /// A box is set when the clip is added or came with a copied door (it lists that door's leaves), and again only when it
    /// no longer holds the shut leaves (a double rebuilt from the single Civilian door), so a box tuned on a prefab stays. Run by <c>AirlockSkinSetup.Run</c> and
    /// <c>ExternalAirlockSetup.Run</c> after they rebuild their prefabs, and by SS3D → Rendering → Run Content Prefab
    /// Recipes. Tier B recipe, no MenuItem of its own. Lives in the Systems assembly so the audit test can read
    /// <see cref="Drift"/>.
    /// </summary>
    public static class AirlockDoorwayClipRecipe
    {
        private const string TileRoot = "Assets/Content/Data/TileMap/Resources";

        private const string DoorFolder = "Assets/Content/WorldObjects/Structures/Doors/";

        private const string ModelFolder = "Assets/Art/Models/Structures/Doors/";

        public const string MaterialFolder = "Assets/Content/WorldObjects/World/Materials/";

        /// <summary>Each leaf material and its copy with Doorway Clip on, in <see cref="MaterialFolder"/>.</summary>
        public static readonly (string Source, string Doorway)[] MaterialPairs =
        {
            ("Palette", "PaletteDoorway"),
            ("PaletteEmission", "PaletteEmissionDoorway"),
            ("PaletteGlass", "PaletteGlassDoorway"),
            ("GenericShadeless", "GenericShadelessDoorway"),
        };

        /// <summary>
        /// Airlocks drawn by one skinned model: the prefab, the FBX its mesh comes from, and the bones whose triangles are
        /// frame and stay whole (none: the model is all door, and keeps the FBX mesh).
        /// </summary>
        private static readonly (string Prefab, string Fbx, string[] FrameBones)[] SkinnedDoors =
        {
            ("ExternalAirlock", "EmergencyAirlock.fbx", System.Array.Empty<string>()),
            ("SecureAirlock", "SecureAirlock.fbx", new[] { "Bone", "floor plate" }),
            ("SecureMaintenanceAirlock", "SecureMaintAirlock.fbx", new[] { "Bone", "floor plate" }),
        };

        /// <summary>A sliding box's middle height, height and depth: room for the whole leaf above, below, in front and behind.</summary>
        private const float BoxMiddleY = 1f;
        private const float BoxHeight = 3f;
        private const float BoxDepth = 1f;

        /// <summary>How far a shut leaf may reach past its box (its mesh bounds are a little loose).</summary>
        private const float Tolerance = 0.01f;

        /// <summary>How far a skinned door's box reaches past its shut leaves, across and up.</summary>
        private const float SkinnedMargin = 0.005f;

        /// <summary>Room around a re-bound model's shut-to-open sweep, for its culling bounds.</summary>
        private const float CullingPadding = 0.05f;

        private static readonly string[] Leaves = { "LeftDoor", "RightDoor" };

        /// <summary>Sets up every airlock; returns how many prefabs changed.</summary>
        public static int SetupAll()
        {
            Dictionary<Material, Material> doorwayOf = DoorwayMaterials();
            int changed = 0;
            foreach ((string path, int width, string[] frameBones) in Doors())
            {
                SplitModel split = frameBones is { Length: > 0 } ? WriteSplitMesh(path, frameBones) : null;
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    bool prefabChanged = frameBones == null
                        ? SetupSliding(root, width, doorwayOf)
                        : SetupSkinned(root, frameBones, split, doorwayOf);
                    if (!prefabChanged)
                        continue;

                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    changed++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            DB.SaveAssets();
            return changed;
        }

        /// <summary>One line per airlock that isn't set up as <see cref="SetupAll"/> would leave it; empty when current.</summary>
        public static List<string> Drift()
        {
            List<string> drift = new();
            List<(string Path, int Width, string[] FrameBones)> doors = Doors().ToList();
            if (!doors.Any(door => door.FrameBones == null))
                drift.Add("No door tile has a sliding airlock prefab");

            foreach ((string prefabName, string _, string[] _) in SkinnedDoors)
            {
                if (!doors.Any(door => System.IO.Path.GetFileNameWithoutExtension(door.Path) == prefabName))
                    drift.Add($"No door tile has the skinned airlock {prefabName} (with one skinned model)");
            }

            foreach ((string path, int _, string[] frameBones) in doors)
            {
                GameObject prefab = DB.LoadAssetAtPath<GameObject>(path);
                if (!prefab.TryGetComponent(out DoorwayClip clip))
                {
                    drift.Add($"{path}: no DoorwayClip");
                    continue;
                }

                if (frameBones == null)
                    SlidingDrift(path, prefab, clip, drift);
                else
                    SkinnedDrift(path, prefab, clip, frameBones, drift);
            }

            return drift;
        }

        /// <summary>Every door tile's airlock prefab, how many tiles wide it is, and a skinned door's frame bones (null when sliding).</summary>
        private static IEnumerable<(string Path, int Width, string[] FrameBones)> Doors()
        {
            SortedDictionary<string, (int Width, string[] FrameBones)> doors = new();
            foreach (string guid in DB.FindAssets("t:TileObjectSo", new[] { TileRoot }))
            {
                TileObjectSo tile = DB.LoadAssetAtPath<TileObjectSo>(DB.GUIDToAssetPath(guid));
                if (tile == null || tile.genericType != TileObjectGenericType.Door || tile.PrefabAsset == null || string.IsNullOrEmpty(tile.PrefabAsset.Id))
                    continue;

                string path = DB.GUIDToAssetPath(tile.PrefabAsset.Id);
                GameObject prefab = string.IsNullOrEmpty(path) ? null : DB.LoadAssetAtPath<GameObject>(path);
                if (prefab == null)
                    continue;

                if (Leaves.All(leaf => prefab.transform.Find(leaf) != null && prefab.transform.Find(leaf).TryGetComponent(out MeshRenderer _)))
                {
                    doors[path] = (Mathf.Max(1, tile.width), null);
                    continue;
                }

                foreach ((string name, string _, string[] frameBones) in SkinnedDoors)
                {
                    if (prefab.name == name && prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length == 1)
                        doors[path] = (Mathf.Max(1, tile.width), frameBones);
                }
            }

            return doors.Select(door => (door.Key, door.Value.Width, door.Value.FrameBones));
        }

        private static void SlidingDrift(string path, GameObject prefab, DoorwayClip clip, List<string> drift)
        {
            List<Renderer> leaves = LeafRenderers(prefab);
            if (!leaves.All(renderer => clip.Renderers.Contains(renderer)))
                drift.Add($"{path}: DoorwayClip doesn't list every leaf renderer");

            foreach (Renderer renderer in leaves)
            {
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (!IsDoorway(material))
                        drift.Add($"{path}: {renderer.name} draws {Name(material)}, not a Doorway material");
                }
            }

            if (!Holds(clip.Center, clip.Size, LeafBounds(prefab, leaves)))
                drift.Add($"{path}: the doorway box cuts into the shut leaves");
        }

        private static void SkinnedDrift(string path, GameObject prefab, DoorwayClip clip, string[] frameBones, List<string> drift)
        {
            SkinnedMeshRenderer skin = prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (clip.Renderers.Count != 1 || clip.Renderers[0] != skin)
                drift.Add($"{path}: DoorwayClip doesn't list just the skinned model");

            Mesh mesh = skin.sharedMesh;
            int leafSlots = mesh != null ? mesh.subMeshCount : 0;
            if (frameBones.Length > 0)
            {
                string meshAsset = SplitMeshPath(path);
                if (mesh == null || DB.GetAssetPath(mesh) != meshAsset)
                    drift.Add($"{path}: the model doesn't draw its split mesh from {meshAsset}");

                leafSlots = SourceMesh(path).subMeshCount;
            }

            Material[] slots = skin.sharedMaterials;
            if (mesh != null && slots.Length != mesh.subMeshCount)
                drift.Add($"{path}: {slots.Length} materials on {mesh.subMeshCount} submeshes");

            for (int i = 0; i < slots.Length; i++)
            {
                bool leaf = i < leafSlots;
                if (IsDoorway(slots[i]) != leaf)
                    drift.Add($"{path}: slot {i} ({(leaf ? "leaves" : "frame")}) draws {Name(slots[i])}");
            }

            if (mesh != null && !Holds(clip.Center, clip.Size, SkinnedBounds(prefab.transform, skin, frameBones)))
                drift.Add($"{path}: the doorway box cuts into the shut leaves (or the model isn't bound where the door stands)");
        }

        private static bool SetupSliding(GameObject root, int width, Dictionary<Material, Material> doorwayOf)
        {
            List<Renderer> leaves = LeafRenderers(root);
            bool changed = false;
            foreach (Renderer renderer in leaves)
            {
                Material[] slots = renderer.sharedMaterials;
                Material[] wanted = slots.Select(slot => slot != null && doorwayOf.TryGetValue(slot, out Material doorway) ? doorway : slot).ToArray();
                if (!wanted.SequenceEqual(slots))
                {
                    renderer.sharedMaterials = wanted;
                    changed = true;
                }
            }

            // The door covers its anchor tile and, when wider, the tiles toward its local -X (TileObjectSo.GetGridOffsetList).
            Bounds box = new(new Vector3(-(width - 1) * 0.5f, BoxMiddleY, 0f), new Vector3(width, BoxHeight, BoxDepth));
            return FitClip(root, leaves, LeafBounds(root, leaves), box) || changed;
        }

        private static bool SetupSkinned(GameObject root, string[] frameBones, SplitModel split, Dictionary<Material, Material> doorwayOf)
        {
            SkinnedMeshRenderer skin = root.GetComponentInChildren<SkinnedMeshRenderer>(true);
            bool changed = false;
            int leafSlots = skin.sharedMesh != null ? skin.sharedMesh.subMeshCount : 0;
            if (split != null)
            {
                leafSlots = split.LeafSlots;
                if (skin.sharedMesh != split.Mesh)
                {
                    skin.sharedMesh = split.Mesh;
                    changed = true;
                }

                if (skin.localBounds.center != split.CullingBounds.center || skin.localBounds.size != split.CullingBounds.size)
                {
                    skin.localBounds = split.CullingBounds;
                    changed = true;
                }
            }

            // The leaves' slots on their Doorway copies; the frame's, after them, on the plain material of the slot they came from.
            Dictionary<Material, Material> plainOf = doorwayOf.ToDictionary(pair => pair.Value, pair => pair.Key);
            Material[] slots = skin.sharedMaterials;
            Material[] wanted = new Material[skin.sharedMesh.subMeshCount];
            for (int i = 0; i < wanted.Length; i++)
            {
                int from = i < leafSlots ? i : split.FrameSourceSlots[i - leafSlots];
                Material material = from < slots.Length ? slots[from] : null;
                Material plain = material != null && plainOf.TryGetValue(material, out Material source) ? source : material;
                wanted[i] = i < leafSlots && plain != null && doorwayOf.TryGetValue(plain, out Material doorway) ? doorway : plain;
            }

            if (!wanted.SequenceEqual(slots))
            {
                skin.sharedMaterials = wanted;
                changed = true;
            }

            // The shut leaves' bounds, a little wider and taller (the ways they leave), with room in front and behind.
            Bounds leaves = SkinnedBounds(root.transform, skin, frameBones);
            Bounds box = new(leaves.center, new Vector3(leaves.size.x + SkinnedMargin * 2f, leaves.size.y + SkinnedMargin * 2f, BoxDepth));
            return FitClip(root, new List<Renderer> { skin }, leaves, box) || changed;
        }

        /// <summary>Adds the clip, lists <paramref name="renderers"/> on it, and sets <paramref name="box"/> when the clip is new, was listing other leaves, or no longer holds the shut ones.</summary>
        private static bool FitClip(GameObject root, List<Renderer> renderers, Bounds shutLeaves, Bounds box)
        {
            bool added = !root.TryGetComponent(out DoorwayClip clip);
            bool changed = added;
            if (added)
                clip = root.AddComponent<DoorwayClip>();

            SerializedObject serialized = new(clip);
            SerializedProperty list = serialized.FindProperty("_renderers");
            bool relisted = list.arraySize != renderers.Count || !renderers.All(renderer => clip.Renderers.Contains(renderer));
            if (relisted)
            {
                list.arraySize = renderers.Count;
                for (int i = 0; i < renderers.Count; i++)
                    list.GetArrayElementAtIndex(i).objectReferenceValue = renderers[i];
                changed = true;
            }

            // A clip listing other leaves (copied from another door) had its box fitted to them.
            if (added || relisted || !Holds(clip.Center, clip.Size, shutLeaves))
            {
                if (clip.Center != box.center || clip.Size != box.size)
                {
                    serialized.FindProperty("_center").vector3Value = box.center;
                    serialized.FindProperty("_size").vector3Value = box.size;
                    changed = true;
                }
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
            return changed;
        }

        /// <summary>A secure airlock's doorway mesh, which of its slots hold leaves, and where its model sweeps.</summary>
        private sealed class SplitModel
        {
            public Mesh Mesh;
            public int LeafSlots;
            public int[] FrameSourceSlots;
            public Bounds CullingBounds;
        }

        /// <summary>
        /// Writes (or rewrites in place, so the prefab keeps its reference) the FBX mesh bound where the door stands, with
        /// each slot's frame triangles moved to a slot after the FBX's own.
        /// </summary>
        private static SplitModel WriteSplitMesh(string prefabPath, string[] frameBones)
        {
            Mesh source = SourceMesh(prefabPath);
            GameObject probe = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                SkinnedMeshRenderer skin = probe.GetComponentInChildren<SkinnedMeshRenderer>(true);
                AnimationClip opening = OpeningClip(probe);
                opening.SampleAnimation(probe, 0f);
                Transform[] bones = skin.bones;
                if (bones.Length != source.bindposes.Length)
                    throw new System.InvalidOperationException($"{prefabPath}: {bones.Length} bones on the model, {source.bindposes.Length} in {source.name}");

                // Only the rig's offset comes out: the root bone binds where the clips pose it, and every bone keeps its
                // own binding (the floor plate's shut pose isn't its rest pose). Identity once the FBX binds in place.
                int rootBone = System.Array.IndexOf(bones, skin.rootBone);
                Matrix4x4 correction = (bones[rootBone].localToWorldMatrix * source.bindposes[rootBone]).inverse * skin.transform.localToWorldMatrix;
                Matrix4x4[] bindposes = source.bindposes.Select(bind => bind * correction).ToArray();
                bool[] frame = bones.Select(bone => frameBones.Contains(bone.name)).ToArray();
                BoneWeight[] weights = source.boneWeights;
                List<List<int>> leafSlots = new();
                List<(int Slot, List<int> Triangles)> frameSlots = new();
                for (int sub = 0; sub < source.subMeshCount; sub++)
                {
                    List<int> leaf = new();
                    List<int> fixedPart = new();
                    int[] triangles = source.GetTriangles(sub);
                    for (int t = 0; t < triangles.Length; t += 3)
                    {
                        int frameCorners = 0;
                        for (int corner = 0; corner < 3; corner++)
                        {
                            if (frame[weights[triangles[t + corner]].boneIndex0])
                                frameCorners++;
                        }

                        (frameCorners >= 2 ? fixedPart : leaf).AddRange(new[] { triangles[t], triangles[t + 1], triangles[t + 2] });
                    }

                    leafSlots.Add(leaf);
                    if (fixedPart.Count > 0)
                        frameSlots.Add((sub, fixedPart));
                }

                string assetPath = SplitMeshPath(prefabPath);
                Mesh mesh = DB.LoadAllAssetsAtPath(assetPath).OfType<Mesh>().FirstOrDefault(asset => asset.name == source.name);
                if (mesh == null)
                {
                    mesh = Object.Instantiate(source);
                    mesh.name = source.name;
                    if (DB.LoadMainAssetAtPath(assetPath) == null)
                        DB.CreateAsset(mesh, assetPath);
                    else
                        DB.AddObjectToAsset(mesh, assetPath);
                }
                else
                {
                    EditorUtility.CopySerialized(source, mesh);
                    mesh.name = source.name;
                }

                mesh.bindposes = bindposes;
                mesh.subMeshCount = leafSlots.Count + frameSlots.Count;
                for (int sub = 0; sub < leafSlots.Count; sub++)
                    mesh.SetTriangles(leafSlots[sub], sub);
                for (int i = 0; i < frameSlots.Count; i++)
                    mesh.SetTriangles(frameSlots[i].Triangles, leafSlots.Count + i);
                EditorUtility.SetDirty(mesh);

                // Culling bounds sit in the root bone's space: the whole model, shut and open.
                skin.sharedMesh = mesh;
                Bounds sweep = SkinnedBounds(skin.rootBone, skin, null);
                opening.SampleAnimation(probe, opening.length);
                sweep.Encapsulate(SkinnedBounds(skin.rootBone, skin, null));
                sweep.Expand(CullingPadding * 2f);

                return new SplitModel
                {
                    Mesh = mesh,
                    LeafSlots = leafSlots.Count,
                    FrameSourceSlots = frameSlots.Select(slot => slot.Slot).ToArray(),
                    CullingBounds = new Bounds(Round(sweep.center), Round(sweep.size)),
                };
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(probe);
            }
        }

        private static string SplitMeshPath(string prefabPath) => DoorFolder + System.IO.Path.GetFileNameWithoutExtension(prefabPath) + "Meshes.asset";

        private static Mesh SourceMesh(string prefabPath)
        {
            string prefab = System.IO.Path.GetFileNameWithoutExtension(prefabPath);
            string fbx = ModelFolder + SkinnedDoors.Single(door => door.Prefab == prefab).Fbx;
            return DB.LoadAllAssetsAtPath(fbx).OfType<Mesh>().Single();
        }

        private static AnimationClip OpeningClip(GameObject root) =>
            root.GetComponent<Animator>().runtimeAnimatorController.animationClips.First(clip => clip.name.Contains("Opening"));

        /// <summary>The model's vertices skinned as its bones stand, in <paramref name="space"/>; without <paramref name="frameBones"/>' when given.</summary>
        private static Bounds SkinnedBounds(Transform space, SkinnedMeshRenderer skin, string[] frameBones)
        {
            Mesh mesh = skin.sharedMesh;
            Transform[] bones = skin.bones;
            Matrix4x4[] bindposes = mesh.bindposes;
            Matrix4x4[] toSpace = new Matrix4x4[bones.Length];
            for (int i = 0; i < bones.Length; i++)
                toSpace[i] = space.worldToLocalMatrix * bones[i].localToWorldMatrix * bindposes[i];

            Vector3[] vertices = mesh.vertices;
            BoneWeight[] weights = mesh.boneWeights;
            Bounds bounds = default;
            bool any = false;
            for (int v = 0; v < vertices.Length; v++)
            {
                BoneWeight w = weights[v];
                if (frameBones != null && frameBones.Contains(bones[w.boneIndex0].name))
                    continue;

                Vector3 point = toSpace[w.boneIndex0].MultiplyPoint3x4(vertices[v]) * w.weight0
                    + toSpace[w.boneIndex1].MultiplyPoint3x4(vertices[v]) * w.weight1
                    + toSpace[w.boneIndex2].MultiplyPoint3x4(vertices[v]) * w.weight2
                    + toSpace[w.boneIndex3].MultiplyPoint3x4(vertices[v]) * w.weight3;
                if (!any)
                {
                    bounds = new Bounds(point, Vector3.zero);
                    any = true;
                }
                else
                {
                    bounds.Encapsulate(point);
                }
            }

            return bounds;
        }

        private static Vector3 Round(Vector3 value) =>
            new(Mathf.Round(value.x * 1000f) / 1000f, Mathf.Round(value.y * 1000f) / 1000f, Mathf.Round(value.z * 1000f) / 1000f);

        /// <summary>The leaves and what is drawn on them in the prefab (the indicator panels).</summary>
        private static List<Renderer> LeafRenderers(GameObject root)
        {
            List<Renderer> renderers = new();
            foreach (string leaf in Leaves)
            {
                Transform transform = root.transform.Find(leaf);
                if (transform != null)
                    renderers.AddRange(transform.GetComponentsInChildren<Renderer>(true));
            }

            return renderers;
        }

        /// <summary>The shut leaves' mesh bounds in the door root's space (the prefab is saved shut).</summary>
        private static Bounds LeafBounds(GameObject root, List<Renderer> leaves)
        {
            Bounds bounds = default;
            bool any = false;
            Matrix4x4 toRoot = root.transform.worldToLocalMatrix;
            foreach (Renderer renderer in leaves)
            {
                if (!renderer.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
                    continue;

                Matrix4x4 meshToRoot = toRoot * renderer.transform.localToWorldMatrix;
                Bounds local = filter.sharedMesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 sign = new((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f);
                    Vector3 point = meshToRoot.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents, sign));
                    if (!any)
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        bounds.Encapsulate(point);
                    }
                }
            }

            return bounds;
        }

        private static bool Holds(Vector3 center, Vector3 size, Bounds leaves)
        {
            Vector3 half = new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) * 0.5f + Vector3.one * Tolerance;
            Vector3 min = center - half;
            Vector3 max = center + half;
            return leaves.min.x >= min.x && leaves.min.y >= min.y && leaves.min.z >= min.z
                && leaves.max.x <= max.x && leaves.max.y <= max.y && leaves.max.z <= max.z;
        }

        private static bool IsDoorway(Material material) => material != null && material.IsKeywordEnabled(DoorwayClip.Keyword);

        private static string Name(Material material) => material != null ? material.name : "nothing";

        /// <summary>Source material → its Doorway copy. A leaf already on a copy isn't in it, so a rerun leaves it be.</summary>
        private static Dictionary<Material, Material> DoorwayMaterials()
        {
            Dictionary<Material, Material> doorwayOf = new();
            foreach ((string source, string doorway) in MaterialPairs)
            {
                Material from = DB.LoadAssetAtPath<Material>(MaterialFolder + source + ".mat");
                Material to = DB.LoadAssetAtPath<Material>(MaterialFolder + doorway + ".mat");
                if (from == null || to == null)
                {
                    Debug.LogError($"[AirlockDoorwayClipRecipe] Missing {MaterialFolder}{(from == null ? source : doorway)}.mat");
                    continue;
                }

                doorwayOf[from] = to;
            }

            return doorwayOf;
        }
    }
}
#endif
