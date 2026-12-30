using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture;
using SS3D.Systems.Health;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// A glass table: it holds things, not people (/tg/ <c>/obj/structure/table/glass</c>). Whoever is on it, climbed or walked
    /// over from the next table, falls through a moment later, cut and knocked down, and it leaves its usual shards. A corpse
    /// breaks it too, a weightless body doesn't.
    /// </summary>
    [RequireComponent(typeof(Climbable))]
    public sealed class ShattersUnderfoot : Actor
    {
        /// <summary>How long it creaks before it goes, seconds, so everyone sees the body come up on it first.</summary>
        private const float HoldSeconds = 0.35f;

        /// <summary>combat.md §5: the longest knockdown there is.</summary>
        private const float KnockdownSeconds = 5f;

        /// <summary>The cuts, brute, on both legs together.</summary>
        private const float Cuts = 8f;

        /// <summary>Past any table's integrity.</summary>
        private const float ShatterForce = 100000f;

        private Climbable _climbable;
        private PlacedTileObject _placed;
        private float _underWeight;

        protected override void OnAwake()
        {
            base.OnAwake();
            _climbable = GetComponent<Climbable>();
            _placed = GetComponent<PlacedTileObject>();
        }

        protected override void OnStart()
        {
            base.OnStart();
            AddHandle(UpdateEvent.AddListener(HandleUpdate));
        }

        private void HandleUpdate(ref EventContext context, in UpdateEvent e)
        {
            if (!_climbable.IsServerInitialized || !_climbable.Exists)
            {
                return;
            }

            BodyDraggable body = ClimbSpace.FindBodyOn(_climbable.Surface, floating: false);
            _underWeight = body != null ? _underWeight + Time.deltaTime : 0f;
            if (_underWeight >= HoldSeconds)
            {
                _underWeight = 0f;
                ServerShatter(body);
            }
        }

        private void ServerShatter(BodyDraggable body)
        {
            if (_placed == null || !SubSystems.TryGet(out StructuralDamageSubSystem structural))
            {
                return;
            }

            ClimbSurface surface = _climbable.Surface;
            Vector3 at = ClimbSpace.RootOf(body.gameObject);
            if (SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(ActionMessageKeys.ShattersUnder, body.NetworkObject, _climbable.NetworkObject, null, ActionVisibility.Public);
            }

            structural.TryApplyStructuralDamage(new TileCoord(_placed.MapId, _placed.WorldOrigin), ShatterForce, StructuralDamageSource.Other,
                new Vector3(at.x, surface.Height, at.z), Vector3.up);
            if (body.TryGetComponent(out HumanHealthController health))
            {
                health.ApplyDamage(BodyZone.LeftLeg, Cuts * 0.5f, 0f, HitSide.Center, BruteType.Slash);
                health.ApplyDamage(BodyZone.RightLeg, Cuts * 0.5f, 0f, HitSide.Center, BruteType.Slash);
            }

            if (body.TryGetComponent(out Ragdoll ragdoll))
            {
                ragdoll.ServerKnockdownAtLeast(KnockdownSeconds);
            }
        }
    }
}
