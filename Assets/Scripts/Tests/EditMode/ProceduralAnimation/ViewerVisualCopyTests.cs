using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using UnityEngine;

namespace EditorTests
{
    /// <summary>The viewer's copy of something's looks (<see cref="ViewerVisualCopy"/>): the same parts in the same places, its skins on the copied bones.</summary>
    public class ViewerVisualCopyTests
    {
        private GameObject _source;
        private GameObject _parent;
        private GameObject _elsewhere;
        private Mesh _mesh;

        [SetUp]
        public void SetUp()
        {
            _mesh = new Mesh();
            _parent = new GameObject("Parent");
            _elsewhere = new GameObject("Elsewhere");
            _source = new GameObject("Source");
            Transform bone = Child("Bone");
            bone.localPosition = Vector3.up;
            AddSkin("Skin", true, bone);
            AddSkin("Hidden skin", false, bone);
            AddMesh("Mesh", true);
            AddMesh("Hidden mesh", false);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_source);
            Object.DestroyImmediate(_parent);
            Object.DestroyImmediate(_elsewhere);
            Object.DestroyImmediate(_mesh);
        }

        [Test]
        public void OfAnItem_EveryRendererIsCopiedAsItIs()
        {
            Transform copy = ViewerHeldItem.CopyVisual(_source.transform, _parent.transform);

            Assert.AreEqual(4, copy.GetComponentsInChildren<Renderer>(true).Length);
            Assert.IsTrue(copy.Find("Skin").GetComponent<Renderer>().enabled);
            Assert.IsFalse(copy.Find("Hidden skin").GetComponent<Renderer>().enabled);
            Assert.IsTrue(copy.Find("Mesh").GetComponent<Renderer>().enabled);
            Assert.IsFalse(copy.Find("Hidden mesh").GetComponent<Renderer>().enabled);
            Assert.IsFalse(copy.Find("Skin").GetComponent<SkinnedMeshRenderer>().updateWhenOffscreen);
        }

        [Test]
        public void ForPosing_CopiesOnlyWhatIsDrawn_WithLiveBounds()
        {
            Transform copy = Make(true);

            Assert.AreEqual(2, copy.GetComponentsInChildren<Renderer>(true).Length);
            Assert.IsNotNull(copy.Find("Hidden skin"), "The transform stays: a bone may hang from it.");
            Assert.IsTrue(copy.Find("Skin").GetComponent<SkinnedMeshRenderer>().updateWhenOffscreen);
            Assert.IsNotNull(copy.Find("Mesh").GetComponent<MeshRenderer>());
        }

        [Test]
        public void Skins_HangOnTheCopiedBones_AndLeaveOutOnesNotCopied([Values] bool forPosing)
        {
            Transform copy = Make(forPosing);

            SkinnedMeshRenderer skin = copy.Find("Skin").GetComponent<SkinnedMeshRenderer>();
            Transform bone = copy.Find("Bone");
            Assert.AreEqual(Vector3.up, bone.localPosition);
            Assert.AreSame(bone, skin.rootBone);
            Assert.AreSame(bone, skin.bones[0]);
            Assert.IsTrue(skin.bones[1] == null);
            Assert.AreSame(_mesh, skin.sharedMesh);
        }

        private Transform Make(bool forPosing) =>
            ViewerVisualCopy.Make(_source.transform, _parent.transform, new Dictionary<Transform, Transform>(), forPosing);

        private Transform Child(string name)
        {
            Transform child = new GameObject(name).transform;
            child.SetParent(_source.transform, false);
            return child;
        }

        private void AddSkin(string name, bool shown, Transform bone)
        {
            SkinnedMeshRenderer skin = Child(name).gameObject.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh = _mesh;
            skin.bones = new[] { bone, _elsewhere.transform };
            skin.rootBone = bone;
            skin.updateWhenOffscreen = false;
            skin.enabled = shown;
        }

        private void AddMesh(string name, bool shown)
        {
            GameObject part = Child(name).gameObject;
            part.AddComponent<MeshFilter>().sharedMesh = _mesh;
            part.AddComponent<MeshRenderer>().enabled = shown;
        }
    }
}
