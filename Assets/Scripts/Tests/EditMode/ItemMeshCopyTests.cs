using System.Linq;
using NUnit.Framework;
using SS3D.Rendering.URP;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Tests.EditMode
{
    /// <summary>The bare copy of an item that an open supply crate and a vending machine's shelves show.</summary>
    public sealed class ItemMeshCopyTests
    {
        private const string Tool = "Assets/Content/WorldObjects/Items/Functional/Tools/Engineering/Wrench.prefab";

        private GameObject _source;
        private Transform _parent;
        private Item _item;

        [SetUp]
        public void SetUp()
        {
            _source = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Tool), new Vector3(4f, 1f, -2f), Quaternion.Euler(20f, 70f, 0f));
            _item = _source.GetComponent<Item>();
            _parent = new GameObject("Shelf") { layer = 4 }.transform;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_source);
            Object.DestroyImmediate(_parent.gameObject);
        }

        [Test]
        public void ItIsTheItemsLookAndNothingElse()
        {
            AddPart("InteractionOutline").renderingLayerMask = SelectionRenderingLayers.ExcludeFromSelectionPick;
            Transform copy = ItemMeshCopy.Make(_item, _parent);

            MeshFilter[] own = _source.GetComponentsInChildren<MeshFilter>(true).Where(filter => filter.name != "InteractionOutline").ToArray();
            Assert.That(copy.GetComponentsInChildren<MeshFilter>().Select(filter => filter.sharedMesh),
                Is.EquivalentTo(own.Select(filter => filter.sharedMesh)), "Its meshes, without the outline's shell");
            Assert.That(copy.GetComponentsInChildren<Component>(), Has.All.Matches<Component>(part => part is Transform or MeshFilter or MeshRenderer));
            Assert.That(copy.GetComponentsInChildren<Transform>(), Has.All.Matches<Transform>(part => part.gameObject.layer == 4));
            Assert.That(copy.GetComponentsInChildren<MeshRenderer>(), Has.All.Matches<MeshRenderer>(part => part.shadowCastingMode == ShadowCastingMode.Off));
        }

        [Test]
        public void OnAShelfItLeavesOutWhatIsSwitchedOff()
        {
            AddPart("Disabled").enabled = false;
            AddPart("Inactive").gameObject.SetActive(false);
            int whole = ItemMeshCopy.Make(_item, _parent).childCount;
            Assert.AreEqual(whole - 2, ItemMeshCopy.Make(_item, _parent, true).childCount);
        }

        [Test]
        public void ItsBoundsAreItsOwn_WhereverTheItemLies()
        {
            Bounds lying = ItemMeshCopy.BoundsOf(ItemMeshCopy.Make(_item, _parent), Matrix4x4.identity);
            _source.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Bounds atOrigin = _source.GetComponentInChildren<MeshRenderer>().bounds;
            Assert.Less(Vector3.Distance(atOrigin.center, lying.center), 0.001f);
            Assert.Less(Vector3.Distance(atOrigin.size, lying.size), 0.001f);

            Bounds twice = ItemMeshCopy.BoundsOf(_parent.GetChild(0), Matrix4x4.Scale(Vector3.one * 2f));
            Assert.Less(Vector3.Distance(lying.size * 2f, twice.size), 0.001f);
        }

        [Test]
        public void AnItemWithNothingToShowHasNoCopy()
        {
            foreach (Renderer part in _source.GetComponentsInChildren<Renderer>(true))
            {
                part.enabled = false;
            }

            Assert.IsNull(ItemMeshCopy.Make(_item, _parent, true));
            Assert.AreEqual(0, _parent.childCount, "and leaves nothing behind");
        }

        private MeshRenderer AddPart(string name)
        {
            GameObject part = new(name);
            part.transform.SetParent(_source.transform, false);
            part.AddComponent<MeshFilter>().sharedMesh = _source.GetComponentInChildren<MeshFilter>(true).sharedMesh;
            return part.AddComponent<MeshRenderer>();
        }
    }
}
