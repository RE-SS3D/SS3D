using FishNet.Object;
using SS3D.Core;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Screens;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// A thrown item landing on someone (combat.md §3). The server has the body flinch and give way, and tells those near;
    /// the flinch reaches every client on the body's timeline, and the one hit feels it in their view.
    /// </summary>
    public static class ThrownHit
    {
        /// <summary>Server: <paramref name="item"/>, flying along <paramref name="way"/>, hits <paramref name="health"/>'s body.</summary>
        internal static void ServerLand(Item item, HumanHealthController health, BodyZone zone, Vector3 way)
        {
            float weight = ThrowRules.ThrownWeight(item);
            way.y = 0f;
            // Straight behind the throw, so they are pushed along it wherever on the body it landed.
            Vector3 from = health.transform.position - way.normalized;
            Ragdoll ragdoll = health.GetComponentInParent<Ragdoll>();
            if (HitKnockback.IsCorpse(ragdoll))
            {
                HitKnockback.ServerApplyToCorpse(ragdoll, from, NotedHit.BoneOf(zone), ThrownHitRules.ShoveShare(weight));
            }
            else if (ragdoll == null || !ragdoll.Presentation.IsRagdolled())
            {
                if (health.TryGetComponent(out HumanoidBodyStateMachine body))
                {
                    body.ServerTouch(ThrownHitRules.FlinchCode, from, ThrownHitRules.FlinchStrength(weight));
                }

                Vector3 push = HitKnockback.ServerApply(ragdoll, from, ThrownHitRules.ShoveShare(weight));
                if (push != Vector3.zero)
                {
                    ThrownPush.ServerBegin(ragdoll.gameObject, push);
                }
            }

            InteractionNarration.Raise(new InteractionNarration(ActionMessageKeys.ThrownItemHit, (byte)ActionVisibility.Public, health.GetComponentInParent<NetworkObject>(), null, item.NetworkObject));
        }

        /// <summary>Every client, as a body flinches: its own player's view kicks when a thrown item did it, without a wound's red flash.</summary>
        internal static void ShowInView(HumanoidBodyStateMachine body, byte flinchCode, byte strength)
        {
            if (flinchCode != ThrownHitRules.FlinchCode || body == null || !body.IsOwner || SceneRegistry<CameraFollow>.Count == 0)
            {
                return;
            }

            float kick = HitReaction.ViewKickAmplitude(HealthConstants.HeavyHitStaggerDamage * strength / 3f);
            SceneRegistry<CameraFollow>.All[0].AddImpulse(kick, HealthConstants.ViewKickSeconds);
        }
    }
}
