using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Interactions;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// UI that outlives its target (radial menu, examine overlay) reads a despawned object through
    /// <see cref="IGameObjectProvider"/>: the lookups return null instead of throwing (2026-12-06 playtest NREs).
    /// </summary>
    public sealed class DestroyedInteractionTargetTests
    {
        /// <summary>Reads <c>gameObject</c> straight off the component, the way BodyDraggable did.</summary>
        private sealed class BareTarget : MonoBehaviour, IInteractionTarget, IGameObjectProvider
        {
            public GameObject GameObject => gameObject;

            public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => System.Array.Empty<IInteraction>();
        }

        /// <summary>An Actor-based target, which caches its GameObject.</summary>
        private sealed class ActorTarget : InteractionTargetBehaviour
        {
            public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) => System.Array.Empty<IInteraction>();
        }

        [Test]
        public void GetGameObject_DestroyedBareTarget_IsNull()
        {
            BareTarget target = new GameObject("bare").AddComponent<BareTarget>();
            Object.DestroyImmediate(target.gameObject);

            Assert.IsTrue(ReferenceEquals(((IInteractionTarget)target).GetGameObject(), null));
            Assert.IsNull(((IInteractionTarget)target).GetComponent<Transform>());
        }

        [Test]
        public void GetGameObject_DestroyedActorTarget_IsNull()
        {
            ActorTarget target = new GameObject("actor").AddComponent<ActorTarget>();
            Assert.IsNotNull(target.GameObject); // fills the Actor's cache
            Object.DestroyImmediate(target.gameObject);

            Assert.IsTrue(ReferenceEquals(((IInteractionTarget)target).GetGameObject(), null));
            Assert.IsNull(((IInteractionTarget)target).GetComponentInParent<Transform>());
        }

        [Test]
        public void GetGameObject_TargetWrappingADestroyedObject_IsNull()
        {
            GameObject gameObject = new("wrapped");
            InteractionTargetGameObject target = new(gameObject);
            Object.DestroyImmediate(gameObject);

            Assert.IsTrue(ReferenceEquals(target.GetGameObject(), null));
        }

        [Test]
        public void GetTargets_OfADestroyedObject_AreNone()
        {
            GameObject gameObject = new("gone");
            gameObject.AddComponent<BareTarget>();
            Object.DestroyImmediate(gameObject);

            Assert.IsEmpty(InteractionDiscovery.GetTargetsFromGameObject(null, gameObject));
        }

        [Test]
        public void GetComponentInParent_LiveRootTarget_ReturnsNullWithoutThrowing()
        {
            GameObject gameObject = new("root");
            try
            {
                Assert.IsNull(new InteractionTargetGameObject(gameObject).GetComponentInParent<Rigidbody>());
            }
            finally
            {
                Object.DestroyImmediate(gameObject);
            }
        }

        [Test]
        public void HasDestroyedParticipant_FollowsTheTargetsLifetime()
        {
            BareTarget target = new GameObject("bare").AddComponent<BareTarget>();
            InteractionEvent interactionEvent = new(null, target);
            Assert.IsFalse(interactionEvent.HasDestroyedParticipant);

            Object.DestroyImmediate(target.gameObject);

            Assert.IsTrue(interactionEvent.HasDestroyedParticipant);
        }

        [Test]
        public void HasDestroyedParticipant_NoTargetIsNotDestroyed()
        {
            Assert.IsFalse(new InteractionEvent(null, null).HasDestroyedParticipant);
        }

        [Test]
        public void RadialSelection_StopsRunningOnceTheTargetDespawns()
        {
            BareTarget target = new GameObject("bare").AddComponent<BareTarget>();
            InteractionEvent interactionEvent = new(null, target);
            Assert.IsTrue(RadialInteractionSubSystem.CanRunSelection(interactionEvent));

            Object.DestroyImmediate(target.gameObject);

            Assert.IsFalse(RadialInteractionSubSystem.CanRunSelection(interactionEvent));
        }

        [Test]
        public void RadialSelection_NeverRunsWithoutAnEvent()
        {
            Assert.IsFalse(RadialInteractionSubSystem.CanRunSelection(null));
        }
    }
}
