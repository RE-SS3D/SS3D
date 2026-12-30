using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Cloth = SS3D.Systems.Inventory.Containers.Cloth;

namespace EditorTests
{
    public class ClothingCoverageTests
    {
        private const string HumanPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";
        private const string ClothingRoot = "Assets/Content/WorldObjects/Items/Clothing/";
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private Scene _scene;
        private GameObject _human;

        [SetUp]
        public void SetUp()
        {
            _scene = EditorSceneManager.NewPreviewScene();
            _human = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(HumanPath), _scene);
        }

        [TearDown]
        public void TearDown() => EditorSceneManager.ClosePreviewScene(_scene);

        [TestCase("JumpsuitGrey")]
        [TestCase("JumpsuitEngineer")]
        [TestCase("JumpsuitBotany")]
        [TestCase("JumpsuitSecurity")]
        public void WearingJumpsuit_CoversBodyAndRestoresMorphsOnRemoval(string name)
        {
            ClothesDisplayer display = _human.GetComponent<ClothesDisplayer>();
            Item item = CreateItem(name);
            Cloth cloth = item.GetComponent<Cloth>();
            Assert.That(cloth.BodyMeshOverrides, Has.Length.EqualTo(2));
            var legs = _human.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(r => r.name == "HumanLegLeft" || r.name == "HumanLegRight").ToArray();
            Mesh[] original = legs.Select(r => r.sharedMesh).ToArray();
            foreach (SkinnedMeshRenderer leg in legs) leg.SetBlendShapeWeight(leg.sharedMesh.GetBlendShapeIndex("Fat"), 63f);

            Change(display, item, ClothType.Jumpsuit, true);
            foreach (string hidden in new[] { "HumanTorso", "HumanArmLeft", "HumanArmRight", "UnderwearTop", "UnderwearBottom" })
                Assert.That(Renderer(hidden).forceRenderingOff, Is.True, hidden);
            for (int i = 0; i < legs.Length; i++)
            {
                Assert.That(legs[i].sharedMesh, Is.Not.SameAs(original[i]));
                Assert.That(legs[i].GetBlendShapeWeight(legs[i].sharedMesh.GetBlendShapeIndex("Fat")), Is.EqualTo(63f));
            }

            // Outer equipment must not undo jumpsuit coverage when it is taken off first.
            Item suit = CreateItem("SyndicateHardsuit");
            Change(display, suit, ClothType.ExoSuit, true);
            Assert.That(Renderer("Jumpsuit").forceRenderingOff, Is.True);
            Change(display, suit, ClothType.ExoSuit, false);
            Assert.That(Renderer("Jumpsuit").forceRenderingOff, Is.False);
            Assert.That(Renderer("HumanTorso").forceRenderingOff, Is.True);

            Change(display, item, ClothType.Jumpsuit, false);
            Assert.That(Renderer("HumanTorso").forceRenderingOff, Is.False);
            for (int i = 0; i < legs.Length; i++)
            {
                Assert.That(legs[i].sharedMesh, Is.SameAs(original[i]));
                Assert.That(legs[i].GetBlendShapeWeight(legs[i].sharedMesh.GetBlendShapeIndex("Fat")), Is.EqualTo(63f));
            }
        }

        // Every jumpsuit starts as a variant of JumpsuitGrey. One with shorter legs has to drop the ankle-only leg meshes it
        // inherits, or the shins between its hem and the cut vanish.
        [Test]
        public void AnkleMeshes_OnlyGoWithTrousersThatReachThem()
        {
            var worn = (SkinnedMeshRenderer)Renderer("Jumpsuit");
            int checkedGarments = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { ClothingRoot.TrimEnd('/') }))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (!prefab.TryGetComponent(out Cloth cloth) || cloth.BodyMeshOverrides == null) continue;
                foreach (Cloth.BodyMeshOverride coverage in cloth.BodyMeshOverrides)
                    Assert.That(coverage.BodyMesh, Is.SameAs(((SkinnedMeshRenderer)Renderer(coverage.RendererName)).sharedMesh), prefab.name);
                if (!cloth.BodyMeshOverrides.Any(coverage => coverage.RendererName.StartsWith("HumanLeg"))) continue;

                worn.sharedMesh = cloth.GetClothMesh(ClothType.Jumpsuit);
                Mesh baked = new();
                worn.BakeMesh(baked);
                float hem = baked.vertices.Min(v => _human.transform.InverseTransformPoint(worn.transform.TransformPoint(v)).y);
                UnityEngine.Object.DestroyImmediate(baked);
                Assert.That(hem, Is.LessThan(0.17f), $"{prefab.name}'s trousers end above the ankle meshes");
                checkedGarments++;
            }

            Assert.That(checkedGarments, Is.GreaterThanOrEqualTo(5));
        }

        [TestCase("JumpsuitMiner")]
        [TestCase("JumpsuitOveralls")]
        [TestCase("JumpsuitPrisoner")]
        [TestCase("JumpsuitCultistRobes")]
        public void OpenNeckedGarment_LeavesOnlyTheCollarOfTheTorso(string name)
        {
            ClothesDisplayer display = _human.GetComponent<ClothesDisplayer>();
            var torso = (SkinnedMeshRenderer)Renderer("HumanTorso");
            Mesh whole = torso.sharedMesh;
            Item item = CreateItem(name);

            Change(display, item, ClothType.Jumpsuit, true);
            Assert.That(torso.forceRenderingOff, Is.False);
            Assert.That(torso.sharedMesh.triangles.Length, Is.GreaterThan(0).And.LessThan(whole.triangles.Length));

            Change(display, item, ClothType.Jumpsuit, false);
            Assert.That(torso.sharedMesh, Is.SameAs(whole));
        }

        [Test]
        public void AnkleMeshes_KeepExposedSkinSkinningAndEveryMorphFrame()
        {
            Cloth cloth = AssetDatabase.LoadAssetAtPath<GameObject>(ClothingRoot + "JumpsuitGrey.prefab").GetComponent<Cloth>();
            foreach (Cloth.BodyMeshOverride coverage in cloth.BodyMeshOverrides)
            {
                var renderer = (SkinnedMeshRenderer)Renderer(coverage.RendererName);
                Mesh source = coverage.BodyMesh, mask = coverage.CoveredMesh;
                Assert.That(source, Is.SameAs(renderer.sharedMesh));
                Assert.That(mask.triangles.Length, Is.GreaterThan(0).And.LessThan(source.triangles.Length));
                Assert.That(mask.bindposes, Is.EqualTo(source.bindposes));
                Assert.That(mask.blendShapeCount, Is.EqualTo(source.blendShapeCount));
                renderer.sharedMesh = mask;
                Mesh baked = new();
                renderer.BakeMesh(baked);
                Vector3[] restVertices = baked.vertices;
                UnityEngine.Object.DestroyImmediate(baked);
                renderer.sharedMesh = source;
                foreach (int vertex in mask.triangles.Distinct())
                {
                    Vector3 bodyPosition = _human.transform.InverseTransformPoint(renderer.transform.TransformPoint(restVertices[vertex]));
                    Assert.That(bodyPosition.y, Is.LessThanOrEqualTo(0.17001f));
                    BoneWeight w = mask.boneWeights[vertex];
                    Assert.That(w.weight0 + w.weight1 + w.weight2 + w.weight3, Is.EqualTo(1f).Within(0.0001f));
                }
                for (int shape = 0; shape < source.blendShapeCount; shape++)
                {
                    Assert.That(mask.GetBlendShapeName(shape), Is.EqualTo(source.GetBlendShapeName(shape)));
                    Assert.That(mask.GetBlendShapeFrameCount(shape), Is.EqualTo(source.GetBlendShapeFrameCount(shape)));
                    for (int frame = 0; frame < source.GetBlendShapeFrameCount(shape); frame++)
                    {
                        Vector3[] original = new Vector3[source.vertexCount], covered = new Vector3[mask.vertexCount];
                        source.GetBlendShapeFrameVertices(shape, frame, original, null, null);
                        mask.GetBlendShapeFrameVertices(shape, frame, covered, null, null);
                        Assert.That(covered.Take(original.Length), Is.EqualTo(original));
                    }
                }
            }
        }

        [Test]
        public void HardsuitSuit_HidesGlovesAndHands_AndRestoresOnRemoval()
        {
            ClothesDisplayer display = _human.GetComponent<ClothesDisplayer>();
            Item gloves = CreateItem("GloveSyndicate");
            Item suit = CreateItem("SyndicateHardsuit");

            Change(display, gloves, ClothType.GloveLeft, true);
            Change(display, gloves, ClothType.GloveRight, true);
            Assert.That(Renderer("GloveLeft").forceRenderingOff, Is.False);
            Assert.That(Renderer("GloveRight").forceRenderingOff, Is.False);

            Change(display, suit, ClothType.ExoSuit, true);
            Assert.That(Renderer("GloveLeft").forceRenderingOff, Is.True);
            Assert.That(Renderer("GloveRight").forceRenderingOff, Is.True);
            Assert.That(Renderer("HumanHandLeft").forceRenderingOff, Is.True);
            Assert.That(Renderer("HumanHandRight").forceRenderingOff, Is.True);

            Change(display, suit, ClothType.ExoSuit, false);
            Assert.That(Renderer("GloveLeft").forceRenderingOff, Is.False);
            Assert.That(Renderer("GloveRight").forceRenderingOff, Is.False);
            Assert.That(Renderer("HumanHandLeft").forceRenderingOff, Is.False);
            Assert.That(Renderer("HumanHandRight").forceRenderingOff, Is.False);
        }

        [TestCase("SyndicateHardsuitHelmet")]
        [TestCase("AtmosHardsuitHelmet")]
        [TestCase("EngineerHardsuitHelmet")]
        [TestCase("MedicalHardsuitHelmet")]
        [TestCase("RadiationHood")]
        public void EnclosedHelmet_HidesHairMasksEyewearEarwearAndFacialStyle_AndRestoresOnRemoval(string helmetName)
        {
            ClothesDisplayer display = _human.GetComponent<ClothesDisplayer>();
            Item mask = CreateItem("FacewearGasMask");
            Item glasses = CreateItem("Sunglasses");
            Item headset = CreateItem("Headset");
            Item helmet = CreateItem(helmetName);
            Renderer hair = StyleRenderer("HairSocket", "Mohawk");
            Renderer beard = StyleRenderer("FacialHairSocket", "FullBeard");
            Renderer brows = StyleRenderer("EyebrowSocket", "Brows");

            Change(display, mask, ClothType.Mask, true);
            Change(display, glasses, ClothType.Glasses, true);
            Change(display, headset, ClothType.EarLeft, true);
            Assert.That(Renderer("Mask").forceRenderingOff, Is.False);
            Assert.That(Renderer("Glasses").forceRenderingOff, Is.False);
            Assert.That(Renderer("EarWearLeft").forceRenderingOff, Is.False);
            Assert.That(hair.forceRenderingOff, Is.False);
            Assert.That(beard.forceRenderingOff, Is.False);
            Assert.That(brows.forceRenderingOff, Is.False);

            Change(display, helmet, ClothType.Head, true);
            Assert.That(Renderer("Mask").forceRenderingOff, Is.True);
            Assert.That(Renderer("Glasses").forceRenderingOff, Is.True);
            Assert.That(Renderer("EarWearLeft").forceRenderingOff, Is.True);
            Assert.That(Renderer("EarWearRight").forceRenderingOff, Is.True);
            Assert.That(hair.forceRenderingOff, Is.True);
            Assert.That(beard.forceRenderingOff, Is.True);
            Assert.That(brows.forceRenderingOff, Is.True);
            Assert.That(Renderer("Hat").forceRenderingOff, Is.False, "Helmet must never hide its own slot");

            Change(display, helmet, ClothType.Head, false);
            Assert.That(Renderer("Mask").forceRenderingOff, Is.False);
            Assert.That(Renderer("Glasses").forceRenderingOff, Is.False);
            Assert.That(Renderer("EarWearLeft").forceRenderingOff, Is.False);
            Assert.That(hair.forceRenderingOff, Is.False);
            Assert.That(beard.forceRenderingOff, Is.False);
            Assert.That(brows.forceRenderingOff, Is.False);
        }

        [Test]
        public void WeldingHelmet_HidesMaskAndEyewear_ButLeavesHairEarwearAndFacialStyle()
        {
            ClothesDisplayer display = _human.GetComponent<ClothesDisplayer>();
            Item mask = CreateItem("FacewearGasMask");
            Item glasses = CreateItem("Sunglasses");
            Item headset = CreateItem("Headset");
            Item helmet = CreateItem("WeldingMask");
            Renderer hair = StyleRenderer("HairSocket", "Mohawk");
            Renderer beard = StyleRenderer("FacialHairSocket", "FullBeard");
            Renderer brows = StyleRenderer("EyebrowSocket", "Brows");

            Change(display, mask, ClothType.Mask, true);
            Change(display, glasses, ClothType.Glasses, true);
            Change(display, headset, ClothType.EarLeft, true);

            Change(display, helmet, ClothType.Head, true);
            Assert.That(Renderer("Mask").forceRenderingOff, Is.True);
            Assert.That(Renderer("Glasses").forceRenderingOff, Is.True);
            Assert.That(Renderer("EarWearLeft").forceRenderingOff, Is.False);
            Assert.That(hair.forceRenderingOff, Is.False, "The welding helmet shows the hair");
            Assert.That(beard.forceRenderingOff, Is.False);
            Assert.That(brows.forceRenderingOff, Is.False);
            Assert.That(Renderer("Hat").forceRenderingOff, Is.False, "Helmet must never hide its own slot");

            Change(display, helmet, ClothType.Head, false);
            Assert.That(Renderer("Mask").forceRenderingOff, Is.False);
            Assert.That(Renderer("Glasses").forceRenderingOff, Is.False);
        }

        /// <summary>A spawned hair, beard or eyebrow stand-in under its style socket, as <c>HumanoidStyleApplier</c> places them.</summary>
        private Renderer StyleRenderer(string socketName, string styleName)
        {
            var socket = new GameObject(socketName);
            socket.transform.SetParent(_human.transform, false);
            var style = new GameObject(styleName, typeof(MeshFilter), typeof(MeshRenderer)).GetComponent<Renderer>();
            style.transform.SetParent(socket.transform, false);
            return style;
        }

        private Renderer Renderer(string name) => _human.GetComponentsInChildren<Renderer>(true).First(r => r.name == name);
        private Item CreateItem(string name) => ((GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ClothingRoot + name + ".prefab"), _scene)).GetComponent<Item>();

        private static void Change(ClothesDisplayer display, Item item, ClothType type, bool add)
        {
            // Exercise the same list and client callback used for equip and initial observer sync.
            Type dataType = typeof(ClothesDisplayer).GetNestedType("ClothDisplayData", BindingFlags.NonPublic);
            object data = Activator.CreateInstance(dataType, new object[] { type, item });
            // FishNet 4 codegen makes SyncType fields public.
            object list = typeof(ClothesDisplayer).GetField("_clothedBodyParts", Private | BindingFlags.Public).GetValue(display);
            list.GetType().GetMethod(add ? "Add" : "Remove", new[] { dataType }).Invoke(list, new[] { data });
            MethodInfo callback = typeof(ClothesDisplayer).GetMethod("ClothedBodyPartsOnChange", Private);
            Type operationType = callback.GetParameters()[0].ParameterType;
            callback.Invoke(display, new[] { Enum.Parse(operationType, add ? "Add" : "RemoveAt"), 0, add ? null : data, add ? data : null, false });
        }
    }
}
