using System.Linq;
using FishNet.Object;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Generated;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Audio;
using SS3D.Systems.Comms;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Engineering
{
    public enum ShockOutcome : byte
    {
        /// <summary>Nothing was live: no shock and no sparks.</summary>
        None = 0,

        /// <summary>Sparks, but insulated gloves took it.</summary>
        Insulated = 1,

        /// <summary>The shock went through: a burn on the hand that touched it, and it throws them down.</summary>
        Shocked = 2,
    }

    /// <summary>
    /// A shock from live machine wiring, after /tg/'s <c>shock</c> → <c>electrocute_act</c> with its default timings.
    /// It always sparks (<c>do_sparks</c>); insulated gloves stop the rest. Otherwise the arm that touched it burns, the
    /// body drops and spasms (<see cref="Ragdoll.ServerShock"/>: stiff for /tg/'s 2 s stun, down for its 2 + 6 s, shaking
    /// for its 20 s jitter), speech stutters for 4 s, and a stopped heart starts again. Whoever the victim is dragging,
    /// or is being dragged by, takes it too at three quarters (/tg/'s pull propagation; gloves don't help them). There is
    /// no siemens coefficient or per-power-level damage yet. This is harsher than <c>design/electricity.md</c> §7's "brief
    /// stagger", by the owner's call (2026-12-04, recorded in <c>systems/electricity.md</c>).
    /// </summary>
    public static class Electrocution
    {
        public const float BurnDamage = 10f;

        /// <summary>/tg/ default stun: 2 s stunned before the secondary shock floors you for 1.5 × 4 s.</summary>
        public const float KnockdownSeconds = 8f;

        /// <summary>The stiff spasm at the start (/tg/'s 2 s before the secondary shock).</summary>
        public const float StiffSeconds = 2f;

        /// <summary>/tg/ default jitter_time: the body shakes, fading, this long after the shock.</summary>
        public const float JitterSeconds = 20f;

        /// <summary>/tg/ default stutter_time.</summary>
        public const float StutterSeconds = 4f;

        /// <summary>/tg/: a shock passes to whoever you drag or who drags you at this share.</summary>
        public const float PassedOnShare = 0.75f;

        /// <summary>
        /// Shocks whoever <paramref name="entity"/> is, through the hand on <paramref name="side"/>.
        /// <paramref name="source"/> is what shocked them (the machine), named in the line onlookers see.
        /// </summary>
        public static ShockOutcome ServerShock(Entity entity, HandSide side, NetworkObject source)
        {
            if (PeerGuard.RefuseOnClient(typeof(Electrocution))) return default;
            if (entity == null)
            {
                return ShockOutcome.None;
            }

            PlaySparks(entity.transform.position, entity);
            if (IsInsulated(entity))
            {
                return ShockOutcome.Insulated;
            }

            Electrocute(entity, side == HandSide.Left ? BodyZone.LeftArm : BodyZone.RightArm, BurnDamage, source);

            Entity dragged = DraggedBy(entity);
            if (dragged != null && dragged != entity)
            {
                Electrocute(dragged, BodyZone.Chest, BurnDamage * PassedOnShare, entity.NetworkObject);
            }

            Entity dragger = DraggerOf(entity);
            if (dragger != null && dragger != entity && dragger != dragged)
            {
                BodyZone hand = entity.TryGetComponent(out BodyDraggable body) && body.DraggerHand == HandSide.Left ? BodyZone.LeftArm : BodyZone.RightArm;
                Electrocute(dragger, hand, BurnDamage * PassedOnShare, entity.NetworkObject);
            }

            return ShockOutcome.Shocked;
        }

        /// <summary>
        /// An arc from the supermatter lands on <paramref name="entity"/> (/tg/ <c>supermatter_zap</c> →
        /// <c>electrocute_act</c> with <c>SHOCK_NOSTUN</c>): sparks, then, unless insulated gloves take it, a
        /// <paramref name="burn"/> to the chest and a stutter. Arcs don't floor anyone (stun arcs are cut, plan
        /// decision 4) and don't pass to whoever is being dragged.
        /// </summary>
        public static ShockOutcome ServerArcShock(Entity entity, float burn, NetworkObject source)
        {
            if (PeerGuard.RefuseOnClient(typeof(Electrocution))) return default;
            if (entity == null)
            {
                return ShockOutcome.None;
            }

            PlaySparks(entity.transform.position, entity);
            if (IsInsulated(entity))
            {
                return ShockOutcome.Insulated;
            }

            HumanHealthController health = entity.GetComponentInChildren<HumanHealthController>();
            if (health != null && burn > 0f)
            {
                health.ApplyDamage(BodyZone.Chest, 0f, burn);
            }

            if (entity.TryGetComponent(out LocalSpeechEmitter speech))
            {
                speech.ServerStutterFor(StutterSeconds);
            }

            if (SubSystems.TryGet(out ActionMessageSubSystem messages) && entity.NetworkObject != null)
            {
                if (source != null)
                {
                    messages.Narrate(ActionMessageKeys.ShockedBy, entity.NetworkObject, source, null, ActionVisibility.Public);
                }

                messages.Narrate(ActionMessageKeys.ShockFelt, null, entity.NetworkObject, null, ActionVisibility.TargetOnly);
            }

            return ShockOutcome.Shocked;
        }

        /// <summary>What one body suffers from a shock that got through.</summary>
        private static void Electrocute(Entity entity, BodyZone zone, float burn, NetworkObject source)
        {
            HumanHealthController health = entity.GetComponentInChildren<HumanHealthController>();
            if (health != null)
            {
                // /tg/: a shock restarts a stopped heart (electrocute_act clears the heart attack).
                if (health.Snapshot.IsCardiacArrest)
                {
                    health.TryDefibrillate(BodyZone.Chest);
                }

                health.ApplyDamage(zone, 0f, burn);
            }

            Ragdoll ragdoll = entity.GetComponentInChildren<Ragdoll>();
            if (ragdoll != null)
            {
                ragdoll.ServerShock(KnockdownSeconds, StiffSeconds, JitterSeconds, StutterSeconds);
            }
            else if (entity.TryGetComponent(out LocalSpeechEmitter speech))
            {
                // A cyborg talks but has no body to floor.
                speech.ServerStutterFor(StutterSeconds);
            }

            if (SubSystems.TryGet(out ActionMessageSubSystem messages) && entity.NetworkObject != null)
            {
                if (source != null)
                {
                    messages.Narrate(ActionMessageKeys.ShockedBy, entity.NetworkObject, source, null, ActionVisibility.Public);
                }

                messages.Narrate(ActionMessageKeys.ShockFelt, null, entity.NetworkObject, null, ActionVisibility.TargetOnly);
            }
        }

        /// <summary>The body <paramref name="entity"/> is dragging, if it's a body.</summary>
        private static Entity DraggedBy(Entity entity)
        {
            return entity.NetworkObject != null && DragRegistry.TryGetTarget(entity.NetworkObject, out object target)
                && target is Component component ? component.GetComponentInParent<Entity>() : null;
        }

        /// <summary>Whoever is dragging <paramref name="entity"/>.</summary>
        private static Entity DraggerOf(Entity entity)
        {
            return entity.TryGetComponent(out BodyDraggable body) && body.Dragged && body.DraggerObject != null
                ? body.DraggerObject.GetComponentInParent<Entity>()
                : null;
        }

        /// <summary>A spark at a shocked body (<see cref="Sparks"/>): crackle at hand height, heat on its tile.</summary>
        public static void PlaySparks(Vector3 position, Entity source = null)
        {
            if (PeerGuard.RefuseOnClient(typeof(Electrocution))) return;
            Sparks.ServerEmit(position + (Vector3.up * 1.1f), source);
        }

        /// <summary>Wearing insulated gloves. Either glove slot counts: gloves are worn as a pair.</summary>
        public static bool IsInsulated(Entity entity)
        {
            if (entity == null || !entity.TryGetHumanInventory(out HumanInventory inventory))
            {
                return false;
            }

            foreach (AttachedContainer container in inventory.Containers.Where(IsGloveSlot))
            {
                foreach (Item item in container.Items)
                {
                    if (item != null && item.Asset != null && item.Asset.Id == Items.GloveInsulated)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>The hand the entity has selected, for which arm a shock burns.</summary>
        public static HandSide SelectedSide(Entity entity)
        {
            if (entity != null && entity.TryGetHumanInventory(out HumanInventory inventory)
                && inventory.Hands != null && inventory.Hands.SelectedHand != null)
            {
                return inventory.Hands.SelectedHand.Side;
            }

            return HandSide.Right;
        }

        private static bool IsGloveSlot(AttachedContainer container)
        {
            return container != null && (container.Type == ContainerType.GloveLeft || container.Type == ContainerType.GloveRight);
        }
    }
}
