using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Tile;
using SS3D.Tests;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace EditorTests
{
    public class InteractionRangeCheckTests : EditModeTest
    {
        [Test]
        public void RangeCheck_WithMissingPoint_UsesTargetTransformNotUnlimitedRange()
        {
            CreateGameObject(out GameObject sourceObject, out RangeLimitBehaviour rangeLimit);
            CreateGameObject(out GameObject targetObject, out TargetComponent target);

            sourceObject.transform.position = Vector3.zero;
            rangeLimit.Origin = Vector3.zero;
            rangeLimit.Range = new RangeLimit(1.5f, 2f);
            targetObject.transform.position = new Vector3(10f, 0f, 0f);

            StubInteractionSource source = new(sourceObject);
            InteractionEvent farEvent = new(source, target);

            Assert.IsFalse(farEvent.HasPoint);
            Assert.IsFalse(InteractionExtensions.RangeCheck(farEvent));

            targetObject.transform.position = new Vector3(1f, 0f, 0f);
            InteractionEvent nearEvent = new(source, target);

            Assert.IsTrue(InteractionExtensions.RangeCheck(nearEvent));
        }

        [Test]
        public void RangeCheck_WithHorizontalScale_ShortensOnlyTheHorizontalReach()
        {
            CreateGameObject(out GameObject sourceObject, out RangeLimitBehaviour rangeLimit);
            CreateGameObject(out GameObject targetObject, out TargetComponent target);

            sourceObject.transform.position = Vector3.zero;
            rangeLimit.Origin = Vector3.zero;
            rangeLimit.Range = new RangeLimit(1.5f, 2f);
            // Out of every reach: a point out of range falls back to the target itself, so only the point may decide here.
            targetObject.transform.position = new Vector3(10f, 0f, 0f);
            StubInteractionSource source = new(sourceObject);

            InteractionEvent At(Vector3 point) => new(source, target, point, Vector3.up);

            // 1 m out: inside the full reach, outside half of it.
            Assert.IsTrue(InteractionExtensions.RangeCheck(At(new Vector3(1f, 0f, 0f))));
            Assert.IsFalse(InteractionExtensions.RangeCheck(At(new Vector3(1f, 0f, 0f)), 0.5f));
            Assert.IsTrue(InteractionExtensions.RangeCheck(At(new Vector3(0.7f, 0f, 0f)), 0.5f));

            // Height keeps its full limit, so a high or a low point straight above or below still counts.
            Assert.IsTrue(InteractionExtensions.RangeCheck(At(new Vector3(0.2f, 1.8f, 0f)), 0.5f));
            Assert.IsFalse(InteractionExtensions.RangeCheck(At(new Vector3(0.2f, 2.2f, 0f)), 0.5f));
        }

        [Test]
        public void RangeCheck_WithHorizontalScale_AlsoShortensTheUnresolvedPointFallback()
        {
            CreateGameObject(out GameObject sourceObject, out RangeLimitBehaviour rangeLimit);
            CreateGameObject(out GameObject targetObject, out TargetComponent target);

            sourceObject.transform.position = Vector3.zero;
            rangeLimit.Origin = Vector3.zero;
            rangeLimit.Range = new RangeLimit(1.5f, 2f);
            targetObject.transform.position = new Vector3(1f, 0f, 0f);
            StubInteractionSource source = new(sourceObject);

            Assert.IsTrue(InteractionExtensions.RangeCheck(new InteractionEvent(source, target), 1f));
            Assert.IsFalse(InteractionExtensions.RangeCheck(new InteractionEvent(source, target), 0.5f));
        }

        [Test]
        public void RangeCheck_MeasuresFromTheReachOriginNotTheInteractionOrigin()
        {
            CreateGameObject(out GameObject sourceObject, out RangeLimitBehaviour rangeLimit);
            CreateGameObject(out GameObject targetObject, out TargetComponent target);

            sourceObject.transform.position = Vector3.zero;
            // A hand at the body's side and a shoulder higher and half a metre ahead of it.
            rangeLimit.Origin = new Vector3(0f, 0.9f, 0f);
            rangeLimit.Reach = new Vector3(0f, 1.1f, 0.5f);
            rangeLimit.Range = new RangeLimit(1.5f, 2f);
            // Far off, so a point out of range is not rescued by ranging against the target itself.
            targetObject.transform.position = new Vector3(50f, 0f, 0f);
            StubInteractionSource source = new(sourceObject);

            InteractionEvent At(Vector3 point) => new(source, target, point, Vector3.up);

            // 1.6 m ahead: 1.6 m from the hand, past the 1.5 m reach, and 1.1 m from the shoulder.
            Assert.IsTrue(InteractionExtensions.RangeCheck(At(new Vector3(0f, 0f, 1.6f))));

            // 1.2 m behind: 1.2 m from the hand, 1.7 m from the shoulder.
            Assert.IsFalse(InteractionExtensions.RangeCheck(At(new Vector3(0f, 0f, -1.2f))));

            // The scale shortens only the horizontal reach, from the shoulder: 1.2 m ahead is 0.7 m out, inside 0.9 m.
            Assert.IsTrue(InteractionExtensions.RangeCheck(At(new Vector3(0f, 0f, 1.2f)), 0.6f));
            Assert.IsFalse(InteractionExtensions.RangeCheck(At(new Vector3(0f, 0f, 1.5f)), 0.6f));

            // The height limit counts from the shoulder too: 2.9 m up is 1.8 m above it, 3.3 m up is 2.2 m.
            Assert.IsTrue(InteractionExtensions.RangeCheck(At(new Vector3(0f, 2.9f, 0.5f))));
            Assert.IsFalse(InteractionExtensions.RangeCheck(At(new Vector3(0f, 3.3f, 0.5f))));
        }

        [Test]
        public void RangeCheck_WithoutAPoint_RangesTheTargetFromTheReachOrigin()
        {
            CreateGameObject(out GameObject sourceObject, out RangeLimitBehaviour rangeLimit);
            CreateGameObject(out GameObject targetObject, out TargetComponent target);

            sourceObject.transform.position = Vector3.zero;
            rangeLimit.Origin = new Vector3(0f, 0.9f, 0f);
            rangeLimit.Reach = new Vector3(0f, 1.1f, 0.5f);
            rangeLimit.Range = new RangeLimit(1.5f, 2f);
            StubInteractionSource source = new(sourceObject);

            // 1.6 m ahead of the hand but 1.1 m from the shoulder.
            targetObject.transform.position = new Vector3(0f, 0f, 1.6f);
            Assert.IsTrue(InteractionExtensions.RangeCheck(new InteractionEvent(source, target)));

            // 1.2 m behind the hand but 1.7 m from the shoulder.
            targetObject.transform.position = new Vector3(0f, 0f, -1.2f);
            Assert.IsFalse(InteractionExtensions.RangeCheck(new InteractionEvent(source, target)));
        }

        [Test]
        public void RangeCheck_WithResolvedPoint_UsesPointDistance()
        {
            CreateGameObject(out GameObject sourceObject, out RangeLimitBehaviour rangeLimit);
            CreateGameObject(out GameObject targetObject, out TargetComponent target);

            sourceObject.transform.position = Vector3.zero;
            rangeLimit.Origin = Vector3.zero;
            rangeLimit.Range = new RangeLimit(1.5f, 2f);
            targetObject.transform.position = new Vector3(10f, 0f, 0f);

            StubInteractionSource source = new(sourceObject);

            Assert.IsFalse(InteractionExtensions.RangeCheck(new InteractionEvent(source, target, new Vector3(10f, 0f, 0f), Vector3.up)));
            Assert.IsTrue(InteractionExtensions.RangeCheck(new InteractionEvent(source, target, new Vector3(1f, 0f, 0f), Vector3.up)));
        }

        [Test]
        public void RangeCheck_WorldOriginHit_IsResolvedPointNotUnset()
        {
            CreateGameObject(out GameObject sourceObject, out RangeLimitBehaviour rangeLimit);
            CreateGameObject(out GameObject targetObject, out TargetComponent target);

            sourceObject.transform.position = new Vector3(0.5f, 0f, 0f);
            rangeLimit.Origin = sourceObject.transform.position;
            rangeLimit.Range = new RangeLimit(1.5f, 2f);
            // Target far away — only a resolved point at origin should pass.
            targetObject.transform.position = new Vector3(50f, 0f, 0f);

            StubInteractionSource source = new(sourceObject);
            InteractionEvent originHit = new(source, target, Vector3.zero, Vector3.up);

            Assert.IsTrue(originHit.HasPoint);
            Assert.IsTrue(InteractionExtensions.RangeCheck(originHit));

            InteractionEvent unset = new(source, target);
            Assert.IsFalse(unset.HasPoint);
            Assert.IsFalse(InteractionExtensions.RangeCheck(unset));
        }

        [Test]
        public void RangeCheck_WallBetweenSourceAndPoint_Blocks()
        {
            StubInteractionSource source = CreateSourceAtOrigin();
            CreateWall(new Vector3(0.6f, 0f, 0f), blocksReach: true);
            CreateGameObject(out GameObject targetObject, out TargetComponent target);
            targetObject.transform.position = new Vector3(1.2f, 0f, 0f);
            Physics.SyncTransforms();

            Assert.IsFalse(InteractionExtensions.RangeCheck(new InteractionEvent(source, target, new Vector3(1.2f, 0f, 0f), Vector3.left)));
            Assert.IsFalse(InteractionExtensions.RangeCheck(new InteractionEvent(source, target)));
        }

        [Test]
        public void RangeCheck_NonBlockingColliderBetween_DoesNotBlock()
        {
            StubInteractionSource source = CreateSourceAtOrigin();
            CreateWall(new Vector3(0.6f, 0f, 0f), blocksReach: false);
            CreateGameObject(out GameObject targetObject, out TargetComponent target);
            targetObject.transform.position = new Vector3(1.2f, 0f, 0f);
            Physics.SyncTransforms();

            Assert.IsTrue(InteractionExtensions.RangeCheck(new InteractionEvent(source, target, new Vector3(1.2f, 0f, 0f), Vector3.left)));
        }

        [Test]
        public void RangeCheck_TargetIsTheBlocker_IsReachable()
        {
            StubInteractionSource source = CreateSourceAtOrigin();
            GameObject wall = CreateWall(new Vector3(1f, 0f, 0f), blocksReach: true);
            TargetComponent target = wall.AddComponent<TargetComponent>();
            Physics.SyncTransforms();

            // Point on the wall's near face, and the unresolved-point fallback.
            Assert.IsTrue(InteractionExtensions.RangeCheck(new InteractionEvent(source, target, new Vector3(0.9f, 0f, 0f), Vector3.left)));
            Assert.IsTrue(InteractionExtensions.RangeCheck(new InteractionEvent(source, target)));
        }

        [Test]
        public void RangeCheck_WallMount_ReachableOnNearFaceOnly()
        {
            StubInteractionSource source = CreateSourceAtOrigin();
            // Wall spans x 0.9..1.1.
            CreateWall(new Vector3(1f, 0f, 0f), blocksReach: true);

            CreateGameObject(out GameObject nearMount, out TargetComponent nearTarget);
            nearMount.transform.position = new Vector3(0.89f, 0f, 0f);
            CreateGameObject(out GameObject farMount, out TargetComponent farTarget);
            farMount.transform.position = new Vector3(1.11f, 0f, 0f);
            Physics.SyncTransforms();

            Assert.IsTrue(InteractionExtensions.RangeCheck(new InteractionEvent(source, nearTarget, new Vector3(0.89f, 0f, 0f), Vector3.left)));
            Assert.IsFalse(InteractionExtensions.RangeCheck(new InteractionEvent(source, farTarget, new Vector3(1.11f, 0f, 0f), Vector3.left)));
        }

        [Test]
        public void RangeCheck_BlockerIsATargetWithoutGameObjectProvider_IsReachable()
        {
            StubInteractionSource source = CreateSourceAtOrigin();
            GameObject door = CreateWall(new Vector3(1f, 0f, 0f), blocksReach: true);
            BareTargetComponent target = door.AddComponent<BareTargetComponent>();
            Physics.SyncTransforms();

            // A point inside the door, past its near face, as an airlock click gives.
            Assert.IsTrue(InteractionExtensions.RangeCheck(new InteractionEvent(source, target, new Vector3(1f, 0f, 0f), Vector3.left)));
        }

        [Test]
        public void RangeCheck_MountInsideWallSolid_ReachableOnlyFromItsFace()
        {
            // Mount at the wall's centre, facing the source; wall spans x 0.9..1.1.
            StubInteractionSource source = CreateSourceAtOrigin();
            CreateWall(new Vector3(1f, 0f, 0f), blocksReach: true);
            CreateGameObject(out GameObject facingUs, out SurfaceTargetComponent facingTarget);
            facingUs.transform.position = new Vector3(1f, 0f, 0f);
            facingTarget.Face = new Vector3(0.9f, 0f, 0f);
            CreateGameObject(out GameObject facingAway, out SurfaceTargetComponent awayTarget);
            facingAway.transform.position = new Vector3(1f, 0f, 0f);
            awayTarget.Face = new Vector3(1.1f, 0f, 0f);
            Physics.SyncTransforms();

            Assert.IsTrue(InteractionExtensions.RangeCheck(new InteractionEvent(source, facingTarget, new Vector3(1f, 0f, 0f), Vector3.left)));
            Assert.IsFalse(InteractionExtensions.RangeCheck(new InteractionEvent(source, awayTarget, new Vector3(1f, 0f, 0f), Vector3.left)));
        }

        // A mount stands in from its tile's centre on a thinner wall and out on a panelled one (WallMountStandoff), while
        // the wall's solid still fills the tile. Standing in once put every mount on a dual-grid wall out of reach.
        [TestCase(-0.0575f)]
        [TestCase(0f)]
        [TestCase(0.095f)]
        public void RangeCheck_WallMountOffItsTileCentre_IsReachableFromItsFace(float standoff)
        {
            StubInteractionSource source = CreateSourceAtOrigin();
            // A full-tile solid spanning x 0.5..1.5, and a mount on it facing the source.
            GameObject wall = CreateWall(new Vector3(1f, 0f, 0f), blocksReach: true);
            wall.GetComponent<BoxCollider>().size = new Vector3(1f, 2f, 1f);
            CreateGameObject(out GameObject mount, out TargetComponent target);
            mount.transform.SetPositionAndRotation(new Vector3(1f - standoff, 0f, 0f), Quaternion.Euler(0f, -90f, 0f));
            TileObjectSo so = ScriptableObject.CreateInstance<TileObjectSo>();
            so.layer = TileLayer.WallMountLow;
            typeof(PlacedTileObject).GetField("_tileObjectSo", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(mount.AddComponent<PlacedTileObject>(), so);
            Physics.SyncTransforms();

            bool reached = InteractionExtensions.RangeCheck(new InteractionEvent(source, target, new Vector3(0.75f, 0f, 0f), Vector3.left));

            Object.DestroyImmediate(so);
            Assert.IsTrue(reached);
        }

        private StubInteractionSource CreateSourceAtOrigin()
        {
            CreateGameObject(out GameObject sourceObject, out RangeLimitBehaviour rangeLimit);
            sourceObject.transform.position = Vector3.zero;
            rangeLimit.Origin = Vector3.zero;
            rangeLimit.Range = new RangeLimit(1.5f, 2f);
            return new StubInteractionSource(sourceObject);
        }

        [Test]
        public void NearestReachPoint_IsOnTheNearestSolidCollider_NotTheFirst()
        {
            CreateGameObject(out GameObject target);
            AddBox(target, new Vector3(3f, 0f, 0f), trigger: false);
            AddBox(target, new Vector3(1f, 0f, 0f), trigger: false);
            Physics.SyncTransforms();

            Assert.AreEqual(0.5f, InteractionExtensions.NearestReachPoint(target, Vector3.zero).x, 0.02f, "The near face of the nearer box");
        }

        [Test]
        public void NearestReachPoint_PrefersASolidColliderToANearerTrigger()
        {
            CreateGameObject(out GameObject target);
            AddBox(target, new Vector3(1f, 0f, 0f), trigger: true);
            AddBox(target, new Vector3(3f, 0f, 0f), trigger: false);
            Physics.SyncTransforms();

            Assert.AreEqual(2.5f, InteractionExtensions.NearestReachPoint(target, Vector3.zero).x, 0.02f);
        }

        [Test]
        public void NearestReachPoint_FallsBackToATrigger_ThenToThePivot()
        {
            CreateGameObject(out GameObject target);
            target.transform.position = new Vector3(4f, 0f, 0f);
            Assert.AreEqual(4f, InteractionExtensions.NearestReachPoint(target, Vector3.zero).x, 0.001f, "No collider: the pivot");

            AddBox(target, new Vector3(2f, 0f, 0f), trigger: true);
            Physics.SyncTransforms();
            Assert.AreEqual(1.5f, InteractionExtensions.NearestReachPoint(target, Vector3.zero).x, 0.02f, "Only a trigger: its near face");
        }

        [Test]
        public void NearestReachPoint_SkipsADisabledCollider()
        {
            CreateGameObject(out GameObject target);
            AddBox(target, new Vector3(1f, 0f, 0f), trigger: false).enabled = false;
            AddBox(target, new Vector3(3f, 0f, 0f), trigger: false);
            Physics.SyncTransforms();

            Assert.AreEqual(2.5f, InteractionExtensions.NearestReachPoint(target, Vector3.zero).x, 0.02f);
        }

        [Test]
        public void RangeCheck_WithoutAPoint_ReachesTheNearestCollider_NotTheFirst()
        {
            StubInteractionSource source = CreateSourceAtOrigin();
            CreateGameObject(out GameObject targetObject, out TargetComponent target);
            AddBox(targetObject, new Vector3(3f, 0f, 0f), trigger: false);
            AddBox(targetObject, new Vector3(1.5f, 0f, 0f), trigger: false);
            Physics.SyncTransforms();

            // The first box's near face is 2.5 m away, past the 1.5 m reach; the second's is 1 m away.
            Assert.IsTrue(InteractionExtensions.RangeCheck(new InteractionEvent(source, target)));
        }

        /// <summary>A 1 m box collider on its own child of <paramref name="parent"/>, centred at <paramref name="centre"/>.</summary>
        private BoxCollider AddBox(GameObject parent, Vector3 centre, bool trigger)
        {
            CreateGameObject(out GameObject child);
            child.transform.SetParent(parent.transform);
            child.transform.position = centre;
            BoxCollider box = child.AddComponent<BoxCollider>();
            box.isTrigger = trigger;
            return box;
        }

        /// <summary>A 0.2 m thick, 2 m tall slab across the X axis, on the Default layer like a real wall.</summary>
        private GameObject CreateWall(Vector3 centre, bool blocksReach)
        {
            CreateGameObject(out GameObject wall, out ReachBlockerBehaviour blocker);
            blocker.Blocks = blocksReach;
            wall.transform.position = centre;
            BoxCollider box = wall.AddComponent<BoxCollider>();
            box.size = new Vector3(0.2f, 2f, 2f);
            return wall;
        }

        /// <summary>Like an airlock: a target that isn't an <see cref="IGameObjectProvider"/>.</summary>
        private sealed class BareTargetComponent : MonoBehaviour, IInteractionTarget
        {
            public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => System.Array.Empty<IInteraction>();
        }

        private sealed class SurfaceTargetComponent : MonoBehaviour, IInteractionTarget, IReachSurface
        {
            public Vector3 Face;

            public Vector3 GetReachPoint(Vector3 point) => Face;

            public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => System.Array.Empty<IInteraction>();
        }

        private sealed class ReachBlockerBehaviour : MonoBehaviour, IReachBlocker
        {
            public bool Blocks = true;

            public bool BlocksReach => Blocks;
        }

        private sealed class RangeLimitBehaviour : MonoBehaviour, IInteractionRangeLimit, IInteractionOriginProvider
        {
            public RangeLimit Range = new(1.5f, 2f);
            public Vector3 Origin;

            /// <summary>Where the reach is measured from; the interaction origin until a test moves it.</summary>
            public Vector3? Reach;

            public RangeLimit GetInteractionRange() => Range;

            public Vector3 InteractionOrigin => Origin;

            public Vector3 ReachOrigin => Reach ?? Origin;
        }

        private sealed class TargetComponent : MonoBehaviour, IInteractionTarget, IGameObjectProvider
        {
            public GameObject GameObject => gameObject;

            public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => System.Array.Empty<IInteraction>();
        }

        /// <summary>
        /// A source that is its own origin provider, as a <c>Hand</c> is: <see cref="InteractionExtensions.RangeCheck(InteractionEvent, float)"/>
        /// reads the reach origin from the source, so the points a test sets on <see cref="RangeLimitBehaviour"/> are passed on.
        /// </summary>
        private sealed class StubInteractionSource : IInteractionSource, IGameObjectProvider, IInteractionOriginProvider
        {
            public StubInteractionSource(GameObject gameObject)
            {
                GameObject = gameObject;
            }

            public GameObject GameObject { get; }

            public Vector3 InteractionOrigin => GameObject.TryGetComponent(out RangeLimitBehaviour limit) ? limit.InteractionOrigin : GameObject.transform.position;

            public Vector3 ReachOrigin => GameObject.TryGetComponent(out RangeLimitBehaviour limit) ? limit.ReachOrigin : GameObject.transform.position;

            public FishNet.Object.NetworkObject NetworkObject => null;

            public IInteractionSource Source { get; set; }

            public bool CanExecuteInteraction(IInteraction interaction) => true;

            public bool CanContinueInteraction() => true;

            public bool CanInteractWithTarget(IInteractionTarget target) => true;

            public void CancelInteraction(InteractionReference reference)
            {
            }


            public void CancelInteraction(InteractionReference reference, DelayedCancelReason reason)

            {

            }

            public void ClientInteract(InteractionEvent interactionEvent, IInteraction interaction, InteractionReference reference)
            {
            }

            public void CreateSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> entries, InteractionEvent context)
            {
            }

            public InteractionInstance GetInstanceFromReference(InteractionReference reference) => null;

            public bool HasInteraction(InteractionReference reference) => false;

            public InteractionReference Interact(InteractionEvent interactionEvent, IInteraction interaction) => new(1);
        }
    }
}
