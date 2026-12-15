using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Utils;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// <see cref="RayLookup{T}"/> finds the nearest match even when more colliders lie on the ray than its 32-hit buffer
    /// holds: a crowded engine room must not let a shot pass through the crystal.
    /// </summary>
    public class RayLookupTests
    {
        // Far from anything else an EditMode scene may hold.
        private static readonly Vector3 Origin = new(0f, 5000f, 0f);

        private readonly List<GameObject> _made = new();

        [TearDown]
        public void TearDown()
        {
            _made.ForEach(Object.DestroyImmediate);
            _made.Clear();
        }

        [Test]
        public void TryFindNearest_FindsTheTargetBehindMoreCollidersThanTheBuffer()
        {
            for (int i = 0; i < 40; i++)
            {
                Box(1f + i * 0.5f);
            }

            Rigidbody target = Box(25f).AddComponent<Rigidbody>();
            target.isKinematic = true;
            Physics.SyncTransforms();

            bool found = RayLookup<Rigidbody>.TryFindNearest(new Ray(Origin, Vector3.forward), 30f, null, out Rigidbody hit, out RaycastHit rayHit);

            Assert.IsTrue(found);
            Assert.AreSame(target, hit);
            Assert.AreEqual(25f - 0.1f, rayHit.distance, 0.01f);
        }

        [Test]
        public void TryFindNearest_TakesTheNearestAcceptedMatch()
        {
            for (int i = 0; i < 40; i++)
            {
                Box(1f + i * 0.5f);
            }

            Rigidbody refused = Box(22f).AddComponent<Rigidbody>();
            refused.isKinematic = true;
            Rigidbody near = Box(24f).AddComponent<Rigidbody>();
            near.isKinematic = true;
            Rigidbody far = Box(26f).AddComponent<Rigidbody>();
            far.isKinematic = true;
            Physics.SyncTransforms();

            bool found = RayLookup<Rigidbody>.TryFindNearest(new Ray(Origin, Vector3.forward), 30f, body => body != refused, out Rigidbody hit, out RaycastHit _);

            Assert.IsTrue(found);
            Assert.AreSame(near, hit);
        }

        private GameObject Box(float distance)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.transform.localScale = Vector3.one * 0.2f;
            box.transform.position = Origin + Vector3.forward * distance;
            _made.Add(box);
            return box;
        }
    }
}
