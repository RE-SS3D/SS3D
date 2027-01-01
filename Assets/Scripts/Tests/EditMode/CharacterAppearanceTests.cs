using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Entities.Character;
using UnityEngine;
using UnityEditor;

namespace EditorTests
{
    public class CharacterAppearanceTests
    {
        [Test]
        public void Default_IsNotSet()
        {
            Assert.That(default(CharacterAppearance).IsSet, Is.False);
        }

        [Test]
        public void Sanitized_IsSetEvenWithTransparentInput()
        {
            CharacterAppearance appearance = new CharacterAppearance { HairColor = new Color32(51, 26, 0, 0) }.Sanitized();

            Assert.That(appearance.IsSet, Is.True);
            Assert.That(appearance.HairColor.a, Is.EqualTo(255));
            Assert.That(appearance.BeardColor.a, Is.EqualTo(255));
        }

        [Test]
        public void PaletteColors_SurviveByteTransport()
        {
            // Regression: FishNet packs Color as hundredths; palette colors must arrive unchanged.
            Color skin = new Color32(140, 87, 60, 255);
            CharacterAppearance appearance = new CharacterAppearance { SkinColor = skin }.Sanitized();
            Assert.That((Color)appearance.SkinColor, Is.EqualTo(skin));
        }

        [Test]
        public void Sanitized_ClampsBodyValuesAndStyles()
        {
            CharacterAppearance appearance = new CharacterAppearance
            {
                Female = 3f,
                Fat = -1f,
                Jaw = float.NaN,
                HairStyle = -4,
                BeardStyle = 2,
            }.Sanitized();

            Assert.That(appearance.Female, Is.EqualTo(1f));
            Assert.That(appearance.Fat, Is.EqualTo(0f));
            Assert.That(appearance.Jaw, Is.EqualTo(0.5f));
            Assert.That(appearance.HairStyle, Is.EqualTo(0));
            Assert.That(appearance.BeardStyle, Is.EqualTo(2));
        }

        [Test]
        public void Sanitized_MakesFaceColorsOpaqueAndRejectsUnknownEyebrowStyles()
        {
            CharacterAppearance appearance = new CharacterAppearance
            {
                SkinColor = new Color32(140, 87, 60, 0),
                EyeColor = new Color32(76, 126, 168, 12),
                EyebrowColor = new Color32(0, 0, 0, 0),
                EyebrowStyle = "not-a-style",
            }.Sanitized();
            Assert.That(appearance.SkinColor, Is.EqualTo(new Color32(140, 87, 60, 255)));
            Assert.That(appearance.EyeColor, Is.EqualTo(new Color32(76, 126, 168, 255)));
            Assert.That(appearance.EyebrowColor.a, Is.EqualTo(255));
            Assert.That(appearance.EyebrowStyle, Is.EqualTo("humaneyebrowsdefault"));
        }

        [TestCase("thin", "humaneyebrowsdainty")]
        [TestCase("thick", "humaneyebrowsbold")]
        [TestCase("none", "none")]
        [TestCase("humaneyebrowsclassic", "humaneyebrowsclassic")]
        public void EyebrowStyles_MigrateExistingPresets(string old, string expected)
        {
            Assert.That(CharacterAppearance.NormalizeEyebrowStyle(old), Is.EqualTo(expected));
        }

        [Test]
        public void FaceTint_IsPerMaterialAndDoesNotChangeOtherCharactersOrSharedAssets()
        {
            const string folder = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanBodyParts/";
            Material skin = AssetDatabase.LoadAssetAtPath<Material>(folder + "HumanSkin.mat");
            Material eyes = AssetDatabase.LoadAssetAtPath<Material>(folder + "HumanEye.mat");
            Color originalSkin = skin.GetColor("_Color");
            Color originalEyes = eyes.GetColor("_Color");
            GameObject first = new("First");
            GameObject second = new("Second");
            try
            {
                MeshRenderer renderer = first.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = new Material[] { skin, eyes };
                MeshRenderer other = second.AddComponent<MeshRenderer>();
                other.sharedMaterials = new Material[] { skin, eyes };
                HumanoidStyleApplier.ApplyFace(first, Color.red, Color.blue, null, Color.black);
                Material[] tinted = renderer.sharedMaterials;
                Assert.That(tinted[0].GetColor("_Color"), Is.EqualTo(Color.red));
                Assert.That(tinted[1].GetColor("_Color"), Is.EqualTo(Color.blue));
                Assert.That(tinted[0].name, Is.EqualTo("HumanSkin"), "slots are found by their material's name");
                Assert.That(renderer.HasPropertyBlock(), Is.False, "a block takes every draw of the body out of the SRP Batcher");
                Assert.That(other.sharedMaterials, Is.EqualTo(new[] { skin, eyes }), "another character keeps the shared materials");

                HumanoidStyleApplier.ApplyFace(first, Color.green, Color.blue, null, Color.black);
                Assert.That(renderer.sharedMaterials, Is.EqualTo(tinted), "a second look recolours the body's own copies, not copies of them");
                Assert.That(tinted[0].GetColor("_Color"), Is.EqualTo(Color.green));
                Assert.That(skin.GetColor("_Color"), Is.EqualTo(originalSkin));
                Assert.That(eyes.GetColor("_Color"), Is.EqualTo(originalEyes));
            }
            finally
            {
                Object.DestroyImmediate(first);
                Object.DestroyImmediate(second);
            }
        }

        [Test]
        public void HairBeardAndBrows_ShareAMaterialButKeepTheirOwnColours()
        {
            Material hair = new(Shader.Find("Universal Render Pipeline/Unlit")) { name = "HumanHair" };
            GameObject style = new("Style");
            GameObject body = new("Body");
            try
            {
                style.AddComponent<MeshRenderer>().sharedMaterial = hair;
                HumanoidStyleApplier.ApplyFace(body, Color.white, Color.white, style, Color.black);
                HumanoidStyleApplier.Apply(body, style, style, Color.red, Color.blue);

                Color TintIn(string socket)
                {
                    Renderer renderer = body.transform.Find(socket).GetComponentInChildren<Renderer>();
                    Assert.That(renderer.HasPropertyBlock(), Is.False, socket);
                    return renderer.sharedMaterial.GetColor("_BaseColor");
                }

                Assert.That(TintIn("HairSocket"), Is.EqualTo(Color.red));
                Assert.That(TintIn("FacialHairSocket"), Is.EqualTo(Color.blue));
                Assert.That(TintIn("EyebrowSocket"), Is.EqualTo(Color.black));
                Assert.That(hair.GetColor("_BaseColor"), Is.EqualTo(Color.white), "the shared asset is untouched");
            }
            finally
            {
                Object.DestroyImmediate(body);
                Object.DestroyImmediate(style);
                Object.DestroyImmediate(hair);
            }
        }

        [Test]
        public void HairAndBeards_CanTakeTheFaceSliders()
        {
            const string folder = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanHair/";
            List<string> problems = new();
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { folder + "Head", folder + "Face" }))
            {
                GameObject style = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                SkinnedMeshRenderer renderer = style.GetComponentInChildren<SkinnedMeshRenderer>(true);
                Mesh mesh = renderer != null ? renderer.sharedMesh : null;
                if (mesh == null)
                {
                    problems.Add(style.name + " has no skinned renderer with a mesh");
                }
                else if (mesh.bindposeCount > 0)
                {
                    problems.Add(style.name + "'s mesh is skinned: with no bones to hang from, it doesn't draw");
                }
                else if (style.name.StartsWith("HumanFaceHair") && mesh.GetBlendShapeIndex(HumanoidMorphApplier.JawWide) < 0)
                {
                    problems.Add(style.name + "'s mesh has no " + HumanoidMorphApplier.JawWide);
                }
            }

            Assert.That(problems, Is.Empty);
        }

        [Test]
        public void SpawnedBeard_FollowsTheJaw()
        {
            GameObject beard = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanHair/Face/HumanFaceHairFull.prefab");
            GameObject body = new("Body");
            try
            {
                HumanoidStyleApplier.Apply(body, null, beard, Color.red, Color.blue);
                HumanoidMorphApplier.Apply(body, 0f, 0f, 0f, 0f, jaw: 1f, height: 0.5f);

                SkinnedMeshRenderer renderer = body.GetComponentInChildren<SkinnedMeshRenderer>();
                Assert.That(renderer.GetBlendShapeWeight(renderer.sharedMesh.GetBlendShapeIndex(HumanoidMorphApplier.JawWide)),
                    Is.EqualTo(100f));
                Assert.That(renderer.GetBlendShapeWeight(renderer.sharedMesh.GetBlendShapeIndex(HumanoidMorphApplier.JawThin)),
                    Is.EqualTo(0f));
            }
            finally
            {
                Object.DestroyImmediate(body);
            }
        }

        [Test]
        public void BeardPickedAfterTheJaw_FollowsItInThePreview()
        {
            GameObject human = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab");
            GameObject beard = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanHair/Face/HumanFaceHairFull.prefab");
            GameObject host = new("Booth");
            CharacterPreviewBooth booth = host.AddComponent<CharacterPreviewBooth>();
            try
            {
                booth.Initialize(human);
                booth.ApplyBodyMorphs(0f, 0f, 0f, 0f, jaw: 1f, height: 0.5f);
                booth.ApplyStyle(null, beard, Color.red, Color.blue);

                SkinnedMeshRenderer renderer = null;
                foreach (SkinnedMeshRenderer candidate in booth.Dummy.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (HumanoidStyleApplier.IsFacialStyle(candidate.transform)) renderer = candidate;
                }

                Assert.That(renderer, Is.Not.Null, "the beard is on the dummy");
                Assert.That(renderer.GetBlendShapeWeight(renderer.sharedMesh.GetBlendShapeIndex(HumanoidMorphApplier.JawWide)),
                    Is.EqualTo(100f));
            }
            finally
            {
                RenderTexture texture = booth.PreviewTexture;
                Object.DestroyImmediate(host);
                if (texture != null) Object.DestroyImmediate(texture);
            }
        }

        [TestCase("HumanHairFry")]
        [TestCase("HumanHairAnime")]
        [TestCase("HumanHairAfro2")]
        public void SpawnedHair_IsNotSquashedForAHat(string style)
        {
            // Regression: spawned hair copied Hat and Mask from the hair built into Human.prefab, which had them on.
            GameObject human = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab");
            GameObject hair = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanHair/Head/" + style + ".prefab");
            GameObject host = new("Booth");
            CharacterPreviewBooth booth = host.AddComponent<CharacterPreviewBooth>();
            try
            {
                booth.Initialize(human);
                SkinnedMeshRenderer builtIn = null;
                foreach (SkinnedMeshRenderer candidate in booth.Dummy.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (candidate.name == "Hair") builtIn = candidate;
                }

                Assert.That(builtIn, Is.Not.Null, "the dummy has the built-in hair");
                builtIn.SetBlendShapeWeight(builtIn.sharedMesh.GetBlendShapeIndex("Hat"), 100f);
                builtIn.SetBlendShapeWeight(builtIn.sharedMesh.GetBlendShapeIndex("Mask"), 100f);
                booth.ApplyBodyMorphs(0f, 0f, 0f, 0f, jaw: 0.5f, height: 0.5f);
                booth.ApplyStyle(hair, null, Color.red, Color.blue);

                SkinnedMeshRenderer renderer = null;
                foreach (SkinnedMeshRenderer candidate in booth.Dummy.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (HumanoidStyleApplier.IsHeadHair(candidate.transform)) renderer = candidate;
                }

                Assert.That(renderer, Is.Not.Null, "the hair is on the dummy");
                Assert.That(renderer.sharedMesh.GetBlendShapeIndex("Mask"), Is.GreaterThanOrEqualTo(0), "the style has the shape");
                for (int i = 0; i < renderer.sharedMesh.blendShapeCount; i++)
                {
                    Assert.That(renderer.GetBlendShapeWeight(i), Is.EqualTo(0f), renderer.sharedMesh.GetBlendShapeName(i));
                }
            }
            finally
            {
                RenderTexture texture = booth.PreviewTexture;
                Object.DestroyImmediate(host);
                if (texture != null) Object.DestroyImmediate(texture);
            }
        }

        [TestCase("  Jane Doe  ", "Jane Doe")]
        [TestCase("<b>Bold</b>", "bBold/b")]
        [TestCase("Line\nBreak", "LineBreak")]
        [TestCase("   ", "")]
        [TestCase(null, "")]
        public void SanitizeName_StripsMarkupControlAndWhitespace(string input, string expected)
        {
            Assert.That(CharacterAppearance.SanitizeName(input), Is.EqualTo(expected));
        }

        [Test]
        public void SanitizeName_TruncatesToMaxLength()
        {
            string name = CharacterAppearance.SanitizeName(new string('a', 100));

            Assert.That(name.Length, Is.EqualTo(CharacterAppearance.MaxNameLength));
        }
    }
}
