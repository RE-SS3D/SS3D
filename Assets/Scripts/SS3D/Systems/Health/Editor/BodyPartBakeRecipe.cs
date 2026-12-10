using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Inventory.Containers.Editor;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using UnityEngine.Rendering;
using DB = UnityEditor.AssetDatabase;

namespace SS3D.Systems.Health.Editor
{
    /// <summary>
    /// Bakes the body part items from the human itself (tier B, rerunnable): each part's mesh is the living body's own
    /// piece, skinned to only the bones it needs, with those bones under the part's model, so the item looks like the
    /// body it came off and flops at its joints (<see cref="BodyPartBones"/>). Each jointed segment of bones gets a
    /// collider fitted to its share of the mesh; every segment but the first is a rigidbody hung from the one above it.
    /// Also makes the arm-with-hand and leg-with-foot items a gib can throw (registered as items), gives the head the
    /// body's head bone, gives every part <see cref="BodyPartLook"/> and takes that back off the parts nested in the human
    /// prefabs. The unbound skinned mesh each part prefab keeps on its root for the living body is turned off in the part
    /// prefabs, so they draw one copy, and kept on in the humans.
    /// </summary>
    public static class BodyPartBakeRecipe
    {
        private const string HumanFolder = "Assets/Content/WorldObjects/Entities/Humanoids/Human/";
        private const string PartsFolder = HumanFolder + "HumanBodyParts/";
        private const string MeshFolder = PartsFolder + "Baked/";
        private const string ItemsConstantsPath = "Assets/Scripts/SS3D/Data/Generated/Items.cs";
        private const string ItemsDatabasePath = "Assets/Content/Data/Databases/Items.asset";

        // Metres the drawn bounds reach past the part at rest, so a flopping forearm isn't culled.
        private const float BoundsMargin = 0.3f;

        // A segment's collider is a capsule when its longest side is this many times its others, else a box.
        private const float CapsuleAspect = 1.6f;

        // Of the root's mass, what each hanging segment weighs.
        private const float SegmentMassShare = 0.35f;

        private const string HeadMesh = "01 Body/HumanHead";

        // The material of the caps closing a body piece where it was cut off its neighbours.
        private const string CutMaterial = "HumanCut";

        // Metres apart two caps are at most to face each other inside a joined part.
        private const float CapTwinDistance = 0.015f;

        private static readonly string[] Humans = { HumanFolder + "Human.prefab", HumanFolder + "TestHuman.prefab" };

        // The head's default hair and eyebrows, drawn until the body's own styles replace them.
        private static readonly string[] DefaultStyles = { "Human Hair", "Human Eyebrows" };

        private static readonly string[] Fingers =
        {
            "c_thumb1", "c_thumb2", "c_thumb3", "c_index1", "c_index2", "c_index3", "c_middle1", "c_middle2", "c_middle3",
            "c_ring1", "c_ring2", "c_ring3",
        };

        private sealed class Part
        {
            public Part(string prefab, string template, string[] sources, string[] bones, string[] segments)
            {
                Prefab = prefab;
                Template = template;
                Sources = sources;
                Bones = bones;
                Segments = segments;
            }

            /// <summary>The prefab's file name in the parts folder.</summary>
            public string Prefab { get; }

            /// <summary>For a new item: the part prefab it is first copied from. Null bakes the prefab in place.</summary>
            public string Template { get; }

            /// <summary>Paths in Human.prefab of the skinned meshes the part is made of; the first's space is the part's.</summary>
            public string[] Sources { get; }

            /// <summary>The human's bones the part keeps. Weights on any other bone go to its nearest kept ancestor.</summary>
            public string[] Bones { get; }

            /// <summary>The bones that start a jointed segment; the first is the root, part of the item's own rigidbody.</summary>
            public string[] Segments { get; }
        }

        private sealed class Baked
        {
            public Mesh Mesh;
            public Material[] Materials;
            public string[] Bones;
            public int[] Parents;
            public Matrix4x4[] Bindposes;
            public Vector3[] Vertices;
            public int[] Owners;
            public Vector3[] Cuts;
        }

        /// <summary>Bakes every part; returns what it did.</summary>
        public static string BakeAll()
        {
            GameObject human = DB.LoadAssetAtPath<GameObject>(Humans[0]);
            Transform armature = human.transform.Find("HumanArmature");
            Dictionary<string, Transform> skeleton = armature.GetComponentsInChildren<Transform>(true)
                .GroupBy(bone => bone.name).ToDictionary(group => group.Key, group => group.First());
            EnsureFolder(MeshFolder);

            // The living body draws its parts with the renderers this bake turns off in the part prefabs: note which it
            // shows now, to keep them so.
            Dictionary<string, Dictionary<string, bool>> shown = Humans.ToDictionary(path => path, NestedPartRenderers);

            List<(string Name, string Id)> constants = new();
            List<string> done = new();
            foreach (Part part in Parts())
            {
                string path = PartsFolder + part.Prefab + ".prefab";
                ObjectAssetReference reference = null;
                bool isNew = !File.Exists(path);
                if (part.Template != null)
                {
                    reference = ImportedItemPrefab.EnsurePrefab(PartsFolder + part.Template + ".prefab", path, part.Prefab);
                }

                Baked baked = Bake(human, skeleton, part);
                Build(path, part, baked, reference, isNew);
                if (reference != null)
                {
                    Register(reference, path, part.Prefab);
                    constants.Add((part.Prefab, reference.Id));
                }

                done.Add($"{part.Prefab} ({baked.Bones.Length} bones, {part.Segments.Length} segments)");
            }

            BuildHead(PartsFolder + "HumanHead.prefab", human);
            int removed = Humans.Sum(path => TidyHuman(path, shown[path]));
            WriteItemConstants(constants);
            return string.Join(", ", done) + $"; looks removed from the humans: {removed}";
        }

        private static IEnumerable<Part> Parts()
        {
            foreach ((string side, string s) in new (string, string)[] { ("Left", "l"), ("Right", "r") })
            {
                string[] arm = { $"upper_arm_{s}", $"forearm_{s}", $"forearm_twist_{s}" };
                string[] hand = new string[] { $"hand_{s}" }.Concat(Fingers.Select(finger => $"{finger}_{s}")).ToArray();
                string[] leg = { $"thigh_{s}", $"lower_leg_{s}" };
                string[] foot = { $"foot_{s}", $"toes_{s}" };
                string armMesh = $"01 Body/HumanArm{side}";
                string handMesh = $"01 Body/Hands/HumanHand{side}";
                string legMesh = $"01 Body/HumanLeg{side}";
                string footMesh = $"01 Body/Feet/Human Foot {side}";

                yield return new Part($"HumanArm{side}", null, new string[] { armMesh }, arm, new string[] { arm[0], arm[1] });
                yield return new Part($"HumanHand{side}", null, new string[] { handMesh }, hand, new string[] { hand[0] });
                yield return new Part($"HumanLeg{side}", null, new string[] { legMesh }, leg, leg);
                yield return new Part($"HumanFoot{side}", null, new string[] { footMesh }, foot, new string[] { foot[0] });
                yield return new Part($"HumanArm{side}Hand", $"HumanArm{side}", new string[] { armMesh, handMesh },
                    arm.Concat(hand).ToArray(), new string[] { arm[0], arm[1], hand[0] });
                yield return new Part($"HumanLeg{side}Foot", $"HumanLeg{side}", new string[] { legMesh, footMesh },
                    leg.Concat(foot).ToArray(), new string[] { leg[0], leg[1], foot[0] });
            }

            yield return new Part("HumanTorso", null, new string[] { "01 Body/HumanTorso" },
                new string[] { "hips", "spine", "chest", "neck", "shoulder_l", "shoulder_r" }, new string[] { "hips", "spine", "chest" });
        }

        // The part's mesh, in the first source's space: its sources' vertices, their weights moved onto the kept bones.
        private static Baked Bake(GameObject human, Dictionary<string, Transform> skeleton, Part part)
        {
            SkinnedMeshRenderer[] sources = part.Sources.Select(path => SourceAt(human, path)).ToArray();
            HashSet<string> kept = new(part.Bones);
            string[] bones = part.Bones.OrderBy(bone => Depth(skeleton[bone])).ToArray();
            Dictionary<string, int> index = bones.Select((bone, i) => (bone, i)).ToDictionary(pair => pair.bone, pair => pair.i);
            int[] parents = bones.Select(bone => KeptAncestor(skeleton[bone].parent, kept) is { } parent ? index[parent] : -1).ToArray();
            if (parents.Skip(1).Any(parent => parent < 0) || bones[0] != part.Segments[0])
            {
                throw new InvalidOperationException($"{part.Prefab}: its bones must hang from {part.Segments[0]} alone");
            }

            Matrix4x4[] bindposes = bones.Select(bone => BindposeOf(sources[0], bone)).ToArray();

            List<Vector3> vertices = new();
            List<Vector3> normals = new();
            List<Vector4> tangents = new();
            List<Vector2> uv = new();
            List<Vector2> uv2 = new();
            List<Color32> colours = new();
            List<BoneWeight> weights = new();
            List<int> owners = new();
            List<Material> materials = new();
            List<List<int>> triangles = new();
            List<string> shapes = new();
            List<(int Offset, Matrix4x4 ToSpace)> placed = new();

            foreach (SkinnedMeshRenderer source in sources)
            {
                Mesh mesh = source.sharedMesh;
                // Into the first source's mesh space through a bone both are bound to. The meshes are stored Z-up, a turn
                // the bind poses carry and the renderers' transforms don't: joined by transform, the hand sat 5 cm off
                // the arm and the foot 30 cm off the leg.
                Matrix4x4 toSpace = bindposes[0].inverse * BindposeOf(source, bones[0]);
                int offset = vertices.Count;
                placed.Add((offset, toSpace));
                int count = mesh.vertexCount;

                vertices.AddRange(mesh.vertices.Select(v => toSpace.MultiplyPoint3x4(v)));
                normals.AddRange(Filled(mesh.normals, count).Select(n => toSpace.MultiplyVector(n).normalized));
                tangents.AddRange(Filled(mesh.tangents, count)
                    .Select(t => { Vector3 v = toSpace.MultiplyVector(t).normalized; return new Vector4(v.x, v.y, v.z, t.w); }));
                uv.AddRange(Filled(mesh.uv, count));
                uv2.AddRange(Filled(mesh.uv2, count));
                colours.AddRange(Filled(mesh.colors32, count, new Color32(255, 255, 255, 255)));

                int[] map = source.bones
                    .Select(bone => bone != null && KeptAncestor(bone, kept) is { } keptBone ? index[keptBone] : 0)
                    .ToArray();
                foreach (BoneWeight weight in mesh.boneWeights)
                {
                    (BoneWeight remapped, int owner) = Remap(weight, map);
                    weights.Add(remapped);
                    owners.Add(owner);
                }

                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    Material material = source.sharedMaterials[Mathf.Min(sub, source.sharedMaterials.Length - 1)];
                    int group = materials.IndexOf(material);
                    if (group < 0)
                    {
                        materials.Add(material);
                        triangles.Add(new List<int>());
                        group = materials.Count - 1;
                    }

                    triangles[group].AddRange(mesh.GetTriangles(sub).Select(vertex => vertex + offset));
                }

                for (int shape = 0; shape < mesh.blendShapeCount; shape++)
                {
                    string name = mesh.GetBlendShapeName(shape);
                    if (!shapes.Contains(name))
                    {
                        shapes.Add(name);
                    }
                }
            }

            string meshPath = MeshFolder + part.Prefab + ".asset";
            Mesh baked = DB.LoadAssetAtPath<Mesh>(meshPath);
            bool isNew = baked == null;
            if (isNew)
            {
                baked = new Mesh();
            }

            baked.Clear();
            baked.ClearBlendShapes();
            baked.name = part.Prefab;
            baked.indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            baked.SetVertices(vertices);
            baked.SetNormals(normals);
            baked.SetTangents(tangents);
            baked.SetUVs(0, uv);
            baked.SetUVs(1, uv2);
            // The rest pose, for the blood the station shader lays on a cut-off part (StationBlood.hlsl): laid out by
            // it, the blood stays put on the part as it bends.
            baked.SetUVs(3, vertices.ConvertAll(vertex => new Vector4(vertex.x, vertex.y, vertex.z, 1f)));
            baked.SetColors(colours);
            baked.subMeshCount = materials.Count;
            for (int group = 0; group < materials.Count; group++)
            {
                baked.SetTriangles(triangles[group], group);
            }

            baked.boneWeights = weights.ToArray();
            baked.bindposes = bindposes;

            foreach (string shape in shapes)
            {
                Vector3[] deltaVertices = new Vector3[vertices.Count];
                Vector3[] deltaNormals = new Vector3[vertices.Count];
                Vector3[] deltaTangents = new Vector3[vertices.Count];
                float frameWeight = 100f;
                for (int s = 0; s < sources.Length; s++)
                {
                    Mesh mesh = sources[s].sharedMesh;
                    int shapeIndex = mesh.GetBlendShapeIndex(shape);
                    if (shapeIndex < 0)
                    {
                        continue;
                    }

                    int frame = mesh.GetBlendShapeFrameCount(shapeIndex) - 1;
                    frameWeight = mesh.GetBlendShapeFrameWeight(shapeIndex, frame);
                    Vector3[] dv = new Vector3[mesh.vertexCount];
                    Vector3[] dn = new Vector3[mesh.vertexCount];
                    Vector3[] dt = new Vector3[mesh.vertexCount];
                    mesh.GetBlendShapeFrameVertices(shapeIndex, frame, dv, dn, dt);
                    (int offset, Matrix4x4 toSpace) = placed[s];
                    for (int v = 0; v < mesh.vertexCount; v++)
                    {
                        deltaVertices[offset + v] = toSpace.MultiplyVector(dv[v]);
                        deltaNormals[offset + v] = toSpace.MultiplyVector(dn[v]);
                        deltaTangents[offset + v] = toSpace.MultiplyVector(dt[v]);
                    }
                }

                baked.AddBlendShapeFrame(shape, frameWeight, deltaVertices, deltaNormals, deltaTangents);
            }

            baked.RecalculateBounds();
            if (isNew)
            {
                DB.CreateAsset(baked, meshPath);
            }
            else
            {
                EditorUtility.SetDirty(baked);
                DB.SaveAssetIfDirty(baked);
            }

            return new Baked
            {
                Mesh = baked,
                Materials = materials.ToArray(),
                Bones = bones,
                Parents = parents,
                Bindposes = bindposes,
                Vertices = vertices.ToArray(),
                Owners = owners.ToArray(),
                Cuts = Caps(vertices, CapTriangles(materials, group => triangles[group]),
                    Enumerable.Range(0, vertices.Count).Select(v => placed.FindLastIndex(source => source.Offset <= v)).ToArray()),
            };
        }

        // The part prefab: its model drawn by the baked mesh on its own bones, one collider a segment, and the segments
        // under the root hung on joints.
        private static void Build(string path, Part part, Baked baked, ObjectAssetReference reference, bool isNew)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                Transform model = root.transform.Find("Model");
                if (model == null || model.childCount == 0)
                {
                    throw new InvalidOperationException(path + " has no Model with its mesh under it");
                }

                // One offset per part: the holder sits on the model, and the model's place under the root is the part's
                // pivot, which the prefab can tune and a rebake keeps. A new item, or one still carrying its template's
                // holder offset, starts with its root at the middle of its own mesh.
                Transform holder = model.GetChild(0);
                Vector3 holderOffset = holder.localPosition;
                holder.localPosition = Vector3.zero;
                bool recentre = reference != null && (isNew || holderOffset != Vector3.zero);
                if (!recentre)
                {
                    model.localPosition += holderOffset;
                }

                ShadowCastingMode shadows = ShadowCastingMode.On;
                bool receiveShadows = true;
                if (holder.TryGetComponent(out MeshRenderer drawn))
                {
                    shadows = drawn.shadowCastingMode;
                    receiveShadows = drawn.receiveShadows;
                }

                DestroyIfAny<MeshCollider>(holder);
                DestroyIfAny<MeshRenderer>(holder);
                DestroyIfAny<MeshFilter>(holder);
                foreach (Transform child in holder.Cast<Transform>().ToArray())
                {
                    UnityEngine.Object.DestroyImmediate(child.gameObject);
                }

                Transform[] bones = new Transform[baked.Bones.Length];
                for (int i = 0; i < bones.Length; i++)
                {
                    int parent = baked.Parents[i];
                    Matrix4x4 local = parent < 0 ? baked.Bindposes[i].inverse : baked.Bindposes[parent] * baked.Bindposes[i].inverse;
                    GameObject bone = new(BodyPartBones.BonePrefix + baked.Bones[i]) { layer = holder.gameObject.layer };
                    bone.transform.SetParent(parent < 0 ? holder : bones[parent], false);
                    bone.transform.localPosition = local.GetColumn(3);
                    bone.transform.localRotation = local.rotation;
                    bone.transform.localScale = local.lossyScale;
                    bones[i] = bone.transform;
                }

                if (!holder.TryGetComponent(out SkinnedMeshRenderer skin))
                {
                    skin = holder.gameObject.AddComponent<SkinnedMeshRenderer>();
                }

                skin.sharedMesh = baked.Mesh;
                skin.bones = bones;
                skin.rootBone = bones[0];
                skin.sharedMaterials = baked.Materials;
                skin.shadowCastingMode = shadows;
                skin.receiveShadows = receiveShadows;
                skin.updateWhenOffscreen = false;
                skin.localBounds = BoundsIn(baked.Bindposes[0], baked.Vertices, Enumerable.Range(0, baked.Vertices.Length), BoundsMargin);

                AddSegments(root, part, baked, bones);
                HideUnbound(root, model);
                if (!holder.TryGetComponent(out BodyPartBones _))
                {
                    holder.gameObject.AddComponent<BodyPartBones>();
                }

                if (recentre)
                {
                    model.localPosition = -baked.Mesh.bounds.center;
                }

                if (reference != null)
                {
                    // A new item is its own item, not the template's.
                    SerializedObject item = new(root.GetComponent<Item>());
                    item.FindProperty("_asset").objectReferenceValue = reference;
                    item.ApplyModifiedPropertiesWithoutUndo();
                }

                SetLook(root, model, null, baked.Cuts);
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void AddSegments(GameObject root, Part part, Baked baked, Transform[] bones)
        {
            HashSet<string> starts = new(part.Segments);
            int[] segmentOf = new int[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                segmentOf[i] = starts.Contains(baked.Bones[i]) ? i : segmentOf[baked.Parents[i]];
            }

            Rigidbody rootBody = root.GetComponent<Rigidbody>();
            Dictionary<int, Rigidbody> bodies = new();
            for (int segment = 0; segment < bones.Length; segment++)
            {
                if (segmentOf[segment] != segment)
                {
                    continue;
                }

                int seg = segment;
                IEnumerable<int> owned = Enumerable.Range(0, baked.Vertices.Length).Where(v => segmentOf[baked.Owners[v]] == seg);
                Bounds bounds = BoundsIn(baked.Bindposes[segment], baked.Vertices, owned, 0f);
                AddCollider(bones[segment].gameObject, bounds);

                if (segment == 0)
                {
                    continue;
                }

                Rigidbody body = bones[segment].gameObject.AddComponent<Rigidbody>();
                body.mass = Mathf.Max(rootBody != null ? rootBody.mass * SegmentMassShare : 0.3f, 0.1f);
                body.linearDamping = 0.2f;
                body.angularDamping = 1.5f;
                body.solverIterations = 12;
                body.solverVelocityIterations = 4;
                body.maxDepenetrationVelocity = 1f;
                bodies[segment] = body;

                int parentSegment = segmentOf[baked.Parents[segment]];
                CharacterJoint joint = bones[segment].gameObject.AddComponent<CharacterJoint>();
                joint.connectedBody = parentSegment == 0 ? rootBody : bodies[parentSegment];
                joint.anchor = Vector3.zero;
                Vector3 axis = Along(bones, baked, segment, bounds);
                joint.axis = axis;
                joint.swingAxis = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                joint.lowTwistLimit = new SoftJointLimit { limit = -40f };
                joint.highTwistLimit = new SoftJointLimit { limit = 40f };
                joint.swing1Limit = new SoftJointLimit { limit = 100f };
                joint.swing2Limit = new SoftJointLimit { limit = 45f };
                joint.enableProjection = true;
                joint.projectionDistance = 0.02f;
                joint.projectionAngle = 15f;
                joint.enablePreprocessing = false;
            }
        }

        // The way a segment's bone points: to its first child bone, else to the middle of its share of the mesh.
        private static Vector3 Along(Transform[] bones, Baked baked, int bone, Bounds bounds)
        {
            int child = Array.IndexOf(baked.Parents, bone);
            Vector3 way = child >= 0 ? bones[child].localPosition : bounds.center;
            return way.sqrMagnitude > 1e-6f ? way.normalized : Vector3.up;
        }

        private static void AddCollider(GameObject bone, Bounds bounds)
        {
            Vector3 size = bounds.size;
            if (size.sqrMagnitude < 1e-6f)
            {
                SphereCollider sphere = bone.AddComponent<SphereCollider>();
                sphere.radius = 0.03f;
                return;
            }

            int longest = 2;
            if (size.x >= size.y && size.x >= size.z)
            {
                longest = 0;
            }
            else if (size.y >= size.z)
            {
                longest = 1;
            }

            float others = (size.x + size.y + size.z - size[longest]) * 0.5f;
            if (size[longest] > others * CapsuleAspect)
            {
                CapsuleCollider capsule = bone.AddComponent<CapsuleCollider>();
                capsule.direction = longest;
                capsule.center = bounds.center;
                capsule.radius = others * 0.5f * 0.85f;
                capsule.height = Mathf.Max(size[longest] * 0.95f, capsule.radius * 2f);
                return;
            }

            BoxCollider box = bone.AddComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = size * 0.9f;
        }

        private static Bounds BoundsIn(Matrix4x4 toBone, Vector3[] vertices, IEnumerable<int> which, float margin)
        {
            bool any = false;
            Bounds bounds = default;
            foreach (int v in which)
            {
                Vector3 point = toBone.MultiplyPoint3x4(vertices[v]);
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

            bounds.Expand(margin * 2f);
            return bounds;
        }

        // A source weight on the kept bones: merged where two source bones land on one, the four heaviest, summing to one.
        private static (BoneWeight Weight, int Owner) Remap(BoneWeight weight, int[] map)
        {
            Dictionary<int, float> sums = new();
            void Add(int bone, float w)
            {
                if (w > 0f)
                {
                    int kept = map[bone];
                    sums[kept] = sums.TryGetValue(kept, out float sum) ? sum + w : w;
                }
            }

            Add(weight.boneIndex0, weight.weight0);
            Add(weight.boneIndex1, weight.weight1);
            Add(weight.boneIndex2, weight.weight2);
            Add(weight.boneIndex3, weight.weight3);
            KeyValuePair<int, float>[] top = sums.OrderByDescending(pair => pair.Value).Take(4).ToArray();
            if (top.Length == 0)
            {
                return (new BoneWeight { boneIndex0 = 0, weight0 = 1f }, 0);
            }

            float total = top.Sum(pair => pair.Value);
            int[] bones = new int[4];
            float[] shares = new float[4];
            for (int i = 0; i < top.Length; i++)
            {
                bones[i] = top[i].Key;
                shares[i] = top[i].Value / total;
            }

            BoneWeight result = new()
            {
                boneIndex0 = bones[0], weight0 = shares[0],
                boneIndex1 = bones[1], weight1 = shares[1],
                boneIndex2 = bones[2], weight2 = shares[2],
                boneIndex3 = bones[3], weight3 = shares[3],
            };
            return (result, top[0].Key);
        }

        // Where a body piece was cut off its neighbours: the middle of each of its cut caps (its HumanCut faces), biggest
        // first. Two caps in one place face each other inside a joined part (an arm's wrist on its hand's), not a cut.
        // `sourceOf` gives the mesh each vertex came from (null: all one).
        private static Vector3[] Caps(IReadOnlyList<Vector3> vertices, IReadOnlyList<int> capTriangles, int[] sourceOf = null)
        {
            // Welded by place first, so a cap split along a UV seam is still one cap; never across two source meshes,
            // so the two caps of a joined wrist stay two.
            Dictionary<(int, Vector3Int), int> welds = new();
            int[] weld = new int[vertices.Count];
            List<Vector3> places = new();
            for (int v = 0; v < vertices.Count; v++)
            {
                (int, Vector3Int) key = (sourceOf != null ? sourceOf[v] : 0, Vector3Int.RoundToInt(vertices[v] * 10000f));
                if (!welds.TryGetValue(key, out int welded))
                {
                    welded = places.Count;
                    welds.Add(key, welded);
                    places.Add(vertices[v]);
                }

                weld[v] = welded;
            }

            int[] capOf = Enumerable.Range(0, places.Count).ToArray();
            int Find(int i)
            {
                while (capOf[i] != i)
                {
                    capOf[i] = capOf[capOf[i]];
                    i = capOf[i];
                }

                return i;
            }

            HashSet<int> onCap = new();
            for (int t = 0; t < capTriangles.Count; t += 3)
            {
                int a = weld[capTriangles[t]];
                onCap.Add(a);
                for (int e = 1; e < 3; e++)
                {
                    int b = weld[capTriangles[t + e]];
                    onCap.Add(b);
                    capOf[Find(b)] = Find(a);
                }
            }

            List<(Vector3 Middle, int Size)> caps = onCap.GroupBy(Find)
                .Select(cap => (cap.Aggregate(Vector3.zero, (sum, v) => sum + places[v]) / cap.Count(), cap.Count()))
                .ToList();
            return caps
                .Where((cap, i) => !caps.Where((_, j) => j != i)
                    .Any(other => Vector3.Distance(other.Middle, cap.Middle) < CapTwinDistance))
                .OrderByDescending(cap => cap.Size)
                .Take(6)
                .Select(cap => cap.Middle)
                .ToArray();
        }

        private static int[] CapTriangles(IReadOnlyList<Material> materials, Func<int, IEnumerable<int>> triangles)
        {
            return Enumerable.Range(0, materials.Count)
                .Where(group => materials[group] != null && materials[group].name == CutMaterial)
                .SelectMany(triangles)
                .ToArray();
        }

        private static Matrix4x4 BindposeOf(SkinnedMeshRenderer source, string bone)
        {
            int index = Array.FindIndex(source.bones, t => t != null && t.name == bone);
            if (index < 0)
            {
                throw new InvalidOperationException($"{source.name} isn't bound to {bone}");
            }

            return source.sharedMesh.bindposes[index];
        }

        private static SkinnedMeshRenderer SourceAt(GameObject human, string path)
        {
            Transform found = human.transform.Find(path);
            SkinnedMeshRenderer source = found != null ? found.GetComponent<SkinnedMeshRenderer>() : null;
            if (source == null)
            {
                throw new InvalidOperationException("No skinned mesh at " + path);
            }

            return source;
        }

        private static string KeptAncestor(Transform bone, HashSet<string> kept)
        {
            for (Transform t = bone; t != null; t = t.parent)
            {
                if (kept.Contains(t.name))
                {
                    return t.name;
                }
            }

            return null;
        }

        private static int Depth(Transform bone)
        {
            int depth = 0;
            for (Transform t = bone.parent; t != null; t = t.parent)
            {
                depth++;
            }

            return depth;
        }

        private static IEnumerable<T> Filled<T>(T[] values, int count, T fill = default)
        {
            return values != null && values.Length == count ? values : Enumerable.Repeat(fill, count);
        }

        private static void DestroyIfAny<T>(Component on) where T : Component
        {
            if (on.TryGetComponent(out T component))
            {
                UnityEngine.Object.DestroyImmediate(component, true);
            }
        }

        private static void SetLook(GameObject root, Transform model, Renderer[] replacedByStyles, Vector3[] cuts)
        {
            // A part never thrown loose before (the torso) had neither its rigidbody nor its grip set: held, it stayed
            // physical, and dropped, it stayed on the hand bone, out of every slot.
            if (root.TryGetComponent(out Item part))
            {
                SerializedObject item = new(part);
                LinkIfUnset(item.FindProperty("_rigidbody"), root.GetComponent<Rigidbody>());
                LinkIfUnset(item.FindProperty(nameof(Item.AttachmentPoint)), root.transform.Find("AttachmentPoint"));
                item.ApplyModifiedPropertiesWithoutUndo();
            }

            if (!root.TryGetComponent(out BodyPartLook look))
            {
                look = root.AddComponent<BodyPartLook>();
            }

            SerializedObject serialized = new(look);
            serialized.FindProperty("_model").objectReferenceValue = model;
            if (replacedByStyles != null)
            {
                SerializedProperty replaced = serialized.FindProperty("_replacedByStyles");
                replaced.arraySize = replacedByStyles.Length;
                for (int i = 0; i < replacedByStyles.Length; i++)
                {
                    replaced.GetArrayElementAtIndex(i).objectReferenceValue = replacedByStyles[i];
                }
            }

            SerializedProperty cutsProperty = serialized.FindProperty("_cuts");
            cutsProperty.arraySize = cuts.Length;
            for (int i = 0; i < cuts.Length; i++)
            {
                cutsProperty.GetArrayElementAtIndex(i).vector3Value = cuts[i];
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void LinkIfUnset(SerializedProperty property, UnityEngine.Object value)
        {
            if (property.objectReferenceValue == null && value != null)
            {
                property.objectReferenceValue = value;
            }
        }

        // The head isn't baked: it keeps its static mesh, takes its body's look, and gets the body's head bone, where the
        // gib puts it and where the body's own hair, beard and eyebrows grow in place of its default hair.
        private static void BuildHead(string path, GameObject human)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                Transform model = root.transform.Find("Model");
                if (model == null || model.childCount == 0)
                {
                    throw new InvalidOperationException(path + " has no Model with its mesh under it");
                }

                Transform holder = model.GetChild(0);
                Matrix4x4 local = BindposeOf(SourceAt(human, HeadMesh), "head").inverse;
                Transform bone = holder.Find(BodyPartBones.BonePrefix + "head");
                if (bone == null)
                {
                    bone = new GameObject(BodyPartBones.BonePrefix + "head") { layer = holder.gameObject.layer }.transform;
                    bone.SetParent(holder, false);
                }

                bone.localPosition = local.GetColumn(3);
                bone.localRotation = local.rotation;
                bone.localScale = Vector3.one;

                Renderer[] replaced = DefaultStyles
                    .Select(name => holder.Find(name))
                    .Where(found => found != null)
                    .Select(found => found.GetComponent<Renderer>())
                    .Where(renderer => renderer != null)
                    .ToArray();
                // Its cut cap, at the neck; the head bone's place without one.
                Mesh headMesh = holder.GetComponent<MeshFilter>().sharedMesh;
                Vector3[] cuts = Caps(headMesh.vertices,
                    CapTriangles(holder.GetComponent<MeshRenderer>().sharedMaterials, headMesh.GetTriangles));
                HideUnbound(root, model);
                SetLook(root, model, replaced, cuts.Length > 0 ? cuts : new Vector3[] { local.GetColumn(3) });
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // A part prefab keeps its body part's skinned mesh on its root, unbound, for the living body that nests it; the
        // part's own copy under its model is what a loose part draws, so the root's is off here and back on in the humans.
        private static void HideUnbound(GameObject root, Transform model)
        {
            foreach (SkinnedMeshRenderer skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (skin.transform.IsChildOf(model) || skin.bones.Any(bone => bone != null))
                {
                    continue;
                }

                skin.enabled = false;
                if (PrefabUtility.IsPartOfPrefabInstance(skin))
                {
                    PrefabUtility.RecordPrefabInstancePropertyModifications(skin);
                }
            }
        }

        // Every skinned renderer a human prefab takes from a part prefab, by its path in the human, and whether it shows.
        private static Dictionary<string, bool> NestedPartRenderers(string path)
        {
            GameObject human = DB.LoadAssetAtPath<GameObject>(path);
            return human.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(FromPartPrefab)
                .GroupBy(skin => PathIn(human.transform, skin.transform))
                .ToDictionary(group => group.Key, group => group.First().enabled);
        }

        private static bool FromPartPrefab(Component component)
        {
            UnityEngine.Object source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(component);
            return source != null && DB.GetAssetPath(source).StartsWith(PartsFolder, StringComparison.Ordinal);
        }

        private static string PathIn(Transform root, Transform target)
        {
            List<string> names = new();
            for (Transform t = target; t != null && t != root; t = t.parent)
            {
                names.Add(t.name);
            }

            names.Reverse();
            return string.Join("/", names);
        }

        // The living body draws its parts itself: the look comes off the parts nested in it, and the part renderers it
        // showed before the bake show again. Returns how many looks came off.
        private static int TidyHuman(string path, Dictionary<string, bool> shown)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                BodyPartLook[] looks = root.GetComponentsInChildren<BodyPartLook>(true);
                foreach (BodyPartLook look in looks)
                {
                    UnityEngine.Object.DestroyImmediate(look);
                }

                bool changed = looks.Length > 0;
                foreach (SkinnedMeshRenderer skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (!shown.TryGetValue(PathIn(root.transform, skin.transform), out bool enabled) || skin.enabled == enabled)
                    {
                        continue;
                    }

                    skin.enabled = enabled;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(skin);
                    changed = true;
                }

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }

                return looks.Length;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // Items database row and Addressables entry (address = name).
        private static void Register(ObjectAssetReference reference, string path, string name)
        {
            global::SS3D.Data.AssetDatabases.AssetDatabase database =
                DB.LoadAssetAtPath<global::SS3D.Data.AssetDatabases.AssetDatabase>(ItemsDatabasePath);
            AddressableAssetSettingsDefaultObject.Settings.CreateOrMoveEntry(reference.Id, database.AssetGroup).address = name;
            database.Assets[reference.Id] = DB.LoadAssetAtPath<GameObject>(path);
            EditorUtility.SetDirty(database);
            EditorUtility.SetDirty(reference);
            DB.SaveAssetIfDirty(database);
            DB.SaveAssetIfDirty(reference);
            DB.SaveAssetIfDirty(database.AssetGroup);
            DB.SaveAssetIfDirty(AddressableAssetSettingsDefaultObject.Settings);
        }

        // Adds the new items' lines to the generated Items.cs, in name order, keeping its line endings.
        private static void WriteItemConstants(List<(string Name, string Id)> entries)
        {
            string path = Path.GetFullPath(ItemsConstantsPath);
            string text = File.ReadAllText(path);
            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            List<string> lines = text.Split(new string[] { newline }, StringSplitOptions.None).ToList();
            Regex constant = new(@"^\s*public const string (\w+) = ""([0-9a-f]+)"";\s*$");
            bool changed = false;
            foreach ((string name, string id) in entries)
            {
                string line = $"        public const string {name} = \"{id}\";";
                int existing = lines.FindIndex(l => constant.Match(l) is { Success: true } m && m.Groups[1].Value == name);
                if (existing >= 0)
                {
                    changed |= lines[existing] != line;
                    lines[existing] = line;
                    continue;
                }

                int insertAt = lines.FindIndex(l => constant.Match(l) is { Success: true } m
                    && string.Compare(m.Groups[1].Value, name, StringComparison.OrdinalIgnoreCase) > 0);
                lines.Insert(insertAt < 0 ? lines.FindLastIndex(l => constant.IsMatch(l)) + 1 : insertAt, line);
                changed = true;
            }

            if (changed)
            {
                File.WriteAllText(path, string.Join(newline, lines));
            }
        }

        private static void EnsureFolder(string folder)
        {
            folder = folder.TrimEnd('/');
            if (DB.IsValidFolder(folder))
            {
                return;
            }

            string parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            EnsureFolder(parent);
            DB.CreateFolder(parent, Path.GetFileName(folder));
        }
    }
}
