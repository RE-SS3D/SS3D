using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Entities.Dragging;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EditorTests
{
    // Guards: what a rope drags on physics isn't held by contacts that shouldn't hold it (dragging.md Pitfalls): an item by
    // the side faces of level floor tiles, a ragdoll by friction on the wall beside a doorway. Walls still stop both ·
    // Not cheaper because: both come from PhysX's own contacts, so it takes real physics steps, in a scene of their own
    public sealed class DragContactsTests
    {
        private const float Step = 0.02f;

        private readonly List<Collider> _taken = new();
        private Scene _scene;
        private PhysicsScene _physics;

        [SetUp]
        public void SetUp()
        {
            _scene = EditorSceneManager.NewPreviewScene();
            _physics = _scene.GetPhysicsScene();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (Collider collider in _taken)
            {
                DragContacts.Release(collider);
            }

            _taken.Clear();
            EditorSceneManager.ClosePreviewScene(_scene);
        }

        [Test]
        public void AFlatItemIsPulledAcrossLevelTilesWhereverItMeetsTheirEdges([NUnit.Framework.Range(0, 19)] int at)
        {
            HashSet<int> floors = LayFloor();
            // A wrench on its side, across the way it is pulled, from a different place each time.
            Rigidbody item = Box("Item", new Vector3(0.55f, 0.04f, 0.19f), new Vector3((at * 0.05f) - 0.5f, 0.02f, -1.9f + (at * 0.013f)));
            DragContacts.SlideOver(Take(item), floors);

            Assert.That(Drag(item, new Vector3(-0.2f, 0f, 1.35f), 1.5f), Is.EqualTo(DragEndReason.None), "the rope never snags");
            Assert.That(item.position.z, Is.GreaterThan(-0.5f), "it kept up across the edges at z -1.5 and -0.5");
        }

        [Test]
        public void AWallStillStopsAnItemOnLevelTiles()
        {
            HashSet<int> floors = LayFloor();
            Box("Wall", new Vector3(6f, 2f, 1f), new Vector3(0f, 1f, 0f), isFixed: true);
            Rigidbody item = Box("Item", new Vector3(0.55f, 0.04f, 0.19f), new Vector3(0f, 0.02f, -1.4f));
            DragContacts.SlideOver(Take(item), floors);

            Assert.That(Drag(item, new Vector3(0f, 0f, 1.35f), 2f), Is.EqualTo(DragEndReason.Snagged), "held back, the rope lets go");
            Assert.That(item.position.z, Is.LessThan(-0.55f), "its front stops at the wall's face, z -0.5");
        }

        [TestCase(0.35f)]
        [TestCase(0.6f)]
        [TestCase(0.75f)]
        public void ABodyPulledIntoTheWallBesideADoorwaySlidesRoundIntoIt(float aside)
        {
            // An opening 0.8 m wide around x 0, as an open airlock leaves.
            Box("Right", new Vector3(2f, 2f, 1f), new Vector3(1.4f, 1f, 0f), isFixed: true);
            Box("Left", new Vector3(2f, 2f, 1f), new Vector3(-1.4f, 1f, 0f), isFixed: true);
            Rigidbody bone = Box("Bone", Vector3.one * 0.3f, new Vector3(aside, 0.15f, -0.75f));
            bone.constraints = RigidbodyConstraints.FreezeRotation;
            bone.useGravity = false; // no floor friction: only the wall's grip is in question
            DragContacts.SlideAlong(Take(bone));

            PullToward(bone, new Vector3(0f, 0f, 1.5f), 3f);

            Assert.That(bone.position.z, Is.GreaterThan(0.5f), "it came through the doorway");
        }

        [Test]
        public void ABodyPulledStraightAtAWallDoesNotPassIt()
        {
            LayFloor();
            Box("Wall", new Vector3(6f, 2f, 1f), new Vector3(0f, 1f, 0f), isFixed: true);
            Rigidbody bone = Box("Bone", Vector3.one * 0.3f, new Vector3(0f, 0.15f, -0.75f));
            DragContacts.SlideAlong(Take(bone));

            PullToward(bone, new Vector3(0f, 0f, 1.5f), 2f);

            Assert.That(bone.position.z, Is.LessThan(-0.6f));
        }

        [Test]
        public void LettingGoGivesTheOrdinaryContactsBack()
        {
            Collider bone = Take(Box("Bone", Vector3.one, Vector3.zero));
            DragContacts.SlideAlong(bone);
            Assert.That(bone.hasModifiableContacts, Is.True);

            DragContacts.Release(bone);

            Assert.That(bone.hasModifiableContacts, Is.False);
        }

        [TestCase(0f, 0f, true, TestName = "A tile level with the item is a floor")]
        [TestCase(-0.014f, 0f, true, TestName = "The plenum under the tiles is")]
        [TestCase(0.004f, 0f, true, TestName = "A tile the item has sunk a hair into is")]
        [TestCase(0.008f, -0.025f, true, TestName = "A floor tile reached from bare lattice is")]
        [TestCase(0.04f, 0f, false, TestName = "A thing it must climb is not")]
        [TestCase(2.6f, 0f, false, TestName = "A wall is not")]
        public void OnlyWhatIsNoHigherThanTheItemsUndersideIsALevelFloor(float top, float underside, bool expected)
        {
            Assert.That(DragRules.IsLevelFloor(top, underside), Is.EqualTo(expected));
        }

        /// <summary>Tiles of a metre around the origin, each its own box, as the station's are.</summary>
        private HashSet<int> LayFloor()
        {
            HashSet<int> floors = new();
            for (int x = -3; x <= 3; x++)
            {
                for (int z = -3; z <= 3; z++)
                {
                    Rigidbody none = Box("Tile", Vector3.one, new Vector3(x, -0.5f, z), isFixed: true, out Collider tile);
                    Assert.That(none == null);
                    floors.Add(tile.GetInstanceID());
                }
            }

            return floors;
        }

        /// <summary>Walks a dragger off at <paramref name="walk"/> with the item on its rope.</summary>
        private DragEndReason Drag(Rigidbody item, Vector3 walk, float seconds)
        {
            GameObject dragger = new("Dragger");
            SceneManager.MoveGameObjectToScene(dragger, _scene);
            dragger.transform.position = item.position + (walk.normalized * 0.8f);
            RopeDrag rope = new(onPhysics: true);
            rope.Begin(item.transform, dragger.transform);
            for (float t = 0f; t < seconds; t += Step)
            {
                dragger.transform.position += walk * Step;
                DragEndReason reason = rope.Advance(item.transform, dragger.transform, Step);
                if (reason != DragEndReason.None)
                {
                    return reason;
                }

                rope.Pull(item, dragger.transform);
                _physics.Simulate(Step);
            }

            return DragEndReason.None;
        }

        /// <summary>The pull a held ragdoll's trunk gets: its velocity is driven toward the dragger.</summary>
        private void PullToward(Rigidbody bone, Vector3 dragger, float seconds)
        {
            for (float t = 0f; t < seconds; t += Step)
            {
                Vector3 toward = dragger - bone.position;
                toward.y = 0f;
                Vector3 planar = bone.linearVelocity;
                planar.y = 0f;
                bone.AddForce(((toward.normalized * 2f) - planar) * 22f, ForceMode.Acceleration);
                _physics.Simulate(Step);
            }
        }

        private Collider Take(Rigidbody body)
        {
            Collider collider = body.GetComponent<Collider>();
            _taken.Add(collider);
            return collider;
        }

        private Rigidbody Box(string name, Vector3 size, Vector3 at, bool isFixed = false) => Box(name, size, at, isFixed, out _);

        private Rigidbody Box(string name, Vector3 size, Vector3 at, bool isFixed, out Collider collider)
        {
            GameObject box = new(name);
            SceneManager.MoveGameObjectToScene(box, _scene);
            box.transform.position = at;
            BoxCollider shape = box.AddComponent<BoxCollider>();
            shape.size = size;
            collider = shape;
            return isFixed ? null : box.AddComponent<Rigidbody>();
        }
    }
}
