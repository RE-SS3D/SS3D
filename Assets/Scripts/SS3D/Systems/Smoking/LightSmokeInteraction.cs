using System.Collections.Generic;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Smoking
{
    /// <summary>
    /// Lights a smoke from something burning in your hand (smoking.md §3): your own, wherever you carry it, one lying about, or
    /// someone else's (/tg/ <c>help_light_cig</c>). The selected hand uses the light on the smoke, or the smoke on the light; a
    /// smoke used on itself never catches from the other hand. A clicked smoke or lighter offers it itself;
    /// <see cref="AddFor"/> adds it for a clicked body.
    /// </summary>
    public sealed class LightSmokeInteraction : IToolInteraction, INarratedInteraction, IHeldOutInteraction
    {
        /// <summary>A held lighter's flame from the point its hand reaches with (m), arm held out.</summary>
        private const float FlameAhead = 0.11f;
        private const float FlameAbove = 0.1f;

        private readonly Smokable _smoke;
        private readonly Item _light;
        private NetworkSmoker _lit;

        /// <param name="smoke">What is lit; null offers nothing.</param>
        /// <param name="light">What lights it; null offers nothing.</param>
        public LightSmokeInteraction(Smokable smoke, Item light)
        {
            _smoke = smoke;
            _light = light;
        }

        public int Priority => 97;

        /// <summary>
        /// The lighting gestures bring the two together on one's own body. The light is held out to someone else's smoke, and
        /// reaches for one lying about as a pickup does.
        /// </summary>
        public InteractionClip Clip
        {
            get
            {
                AttachedContainer container = _smoke != null ? _smoke.Item.Container : null;
                if (container == null)
                {
                    return InteractionClip.PickUp;
                }

                Entity carrier = SmokerBody.Carrier(_smoke.Item);
                if (carrier == null)
                {
                    return InteractionClip.Reach;
                }

                if (carrier != SmokerBody.Carrier(_light))
                {
                    return InteractionClip.HoldOut;
                }

                return container.Type == ContainerType.Mask ? InteractionClip.LightMouth : InteractionClip.LightHeld;
            }
        }

        /// <summary>
        /// Where the hand stops for the flame to meet the end of someone else's smoke, wherever on them the click was. Null for
        /// any other smoke.
        /// </summary>
        public Vector3? HoldOutPoint
        {
            get
            {
                if (Clip != InteractionClip.HoldOut)
                {
                    return null;
                }

                Vector3 end = _smoke.TryGetComponent(out SmokableVisuals visuals) ? _smoke.transform.TransformPoint(visuals.Tip) : _smoke.transform.position;
                Vector3 back = Vector3.ProjectOnPlane(_light.transform.position - end, Vector3.up).normalized;
                return end + (back * FlameAhead) + (Vector3.down * FlameAbove);
            }
        }

        /// <summary>Offers <paramref name="light"/>, held and burning, for the smoke between a clicked body's lips.</summary>
        public static void AddFor(Item light, IInteractionTarget[] targets, List<InteractionEntry> interactions)
        {
            if (!SmokerBody.Burns(light))
            {
                return;
            }

            foreach (IInteractionTarget target in targets)
            {
                Smokable smoke = SmokedBy(target);
                if (smoke != null && !smoke.IsLit)
                {
                    interactions.Add(InteractionEntry.SourceOnly(new LightSmokeInteraction(smoke, light)));
                    return;
                }
            }
        }

        /// <summary>
        /// What a clicked light offers, <paramref name="light"/> being it: to light the smoke of the body acting, in the selected
        /// hand, the other one or the mouth. Every <see cref="ISmokeLight"/> offers it, or a smoke used on it does something else.
        /// </summary>
        public static LightSmokeInteraction WithClicked(Item light, InteractionEvent interactionEvent) =>
            new(SmokerBody.UnlitSmokeFor(HeldItems.GetActingHand(interactionEvent)), light);

        public string GetName(InteractionEvent interactionEvent) => "Light";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Get(InteractionIcons.Ignite);

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            if (_smoke == null || _smoke.IsLit || !SmokerBody.Burns(_light) || !HeldItems.IsItemInActorHands(interactionEvent.Source, _light))
            {
                return false;
            }

            // The selected hand holds one of the two: an empty one takes what it clicks, whatever burns in the other.
            Item held = HeldItems.GetHeldItem(interactionEvent);
            if (held != _light && held != _smoke.Item)
            {
                return false;
            }

            // Your own or one lying about, or the one in another body's hand or mouth.
            return SmokerBody.CanGetAt(interactionEvent, _smoke, _smoke.Item)
                || (SmokerBody.Carrier(_smoke.Item) != null && InteractionExtensions.RangeCheck(interactionEvent.WithTarget(_smoke)));
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            Entity owner = SmokerBody.Carrier(_smoke.Item);
            _lit = _smoke.ServerLight(InteractionNarration.ActorOf(interactionEvent)) ? new NetworkSmoker(owner) : null;
            return false;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            narration = default;
            if (_lit == null)
            {
                return false;
            }

            FishNet.Object.NetworkObject actor = InteractionNarration.ActorOf(interactionEvent);
            bool forOther = _lit.Body != null && _lit.Body != actor;
            narration = new InteractionNarration(forOther ? SmokingLines.LitFor : SmokingLines.Lit, (byte)ActionVisibility.Public, actor,
                forOther ? _lit.Body : null, _smoke.NetworkObject);
            return true;
        }

        private static Smokable SmokedBy(IInteractionTarget target)
        {
            if (target is not IGameObjectProvider provider || provider.GameObject == null || provider.GameObject.TryGetComponent(out Smokable _))
            {
                return null;
            }

            Entity body = provider.GameObject.GetComponentInParent<Entity>();
            return body != null ? SmokerBody.SmokeInMouth(body) : null;
        }

        /// <summary>Whose smoke was lit, null for one lying about.</summary>
        private sealed class NetworkSmoker
        {
            public NetworkSmoker(Entity body) => Body = body != null ? body.NetworkObject : null;

            public FishNet.Object.NetworkObject Body { get; }
        }
    }
}
