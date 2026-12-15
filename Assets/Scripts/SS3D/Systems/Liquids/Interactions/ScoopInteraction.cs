using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Audio;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Substances;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Scoops liquid up off the floor into the held open container (cleaning.md §2), as a cup takes up a puddle in /tg/
    /// (<c>code/game/objects/effects/decals/cleanable.dm</c> <c>item_interaction</c>): as much as it can take of what is
    /// still wet on the tile clicked, in the share it's mixed. A dried stain stays. Above Drop, so a click on a puddle with
    /// a bucket scoops it rather than putting the bucket down in it.
    /// </summary>
    public sealed class ScoopInteraction : IInteraction
    {
        // Less than this lying there is a smear, not worth a scoop.
        private const float LeastLitres = 0.02f;

        // Slosh.ogg in the Sounds database (/tg/ sound/effects/slosh.ogg; JanitorPrefabSetup registers it).
        private const string Slosh = "16296956290847d08910e1853a81153e";

        public int Priority => 6;

        public string GetName(InteractionEvent interactionEvent) => "Scoop up";

        public string GetGenericName() => "ScoopUp";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Fill;

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            return interactionEvent.HasPoint
                   && interactionEvent.Source.GetRootSource() is Hand
                   && TryGetContainer(interactionEvent, out SubstanceContainer container)
                   && !container.Locked && container.RemainingVolumeMl > 1f
                   && InteractionExtensions.RangeCheck(interactionEvent, pointMustReach: true)
                   && FloorLiquidGround.IsFloorAt(interactionEvent.Point, interactionEvent.Normal)
                   && SubSystems.TryGet(out FloorLiquidSubSystem liquids)
                   && liquids.WetLitresAt(interactionEvent.Point) >= LeastLitres;
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            FloorLiquidKinds kinds = FloorLiquidKinds.Current;
            if (kinds == null || !TryGetContainer(interactionEvent, out SubstanceContainer container)
                || !SubSystems.TryGet(out FloorLiquidSubSystem liquids))
            {
                return false;
            }

            FloorLiquidMix scooped = liquids.ServerScoop(interactionEvent.Point, container.RemainingVolumeMl * 0.001f);
            if (scooped.Total <= 0f)
            {
                return false;
            }

            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                ushort reagent = FloorLiquidKinds.ReagentOf((byte)scooped.Kinds[slot]);
                if (reagent != ReagentRegistry.None && scooped.Litres[slot] > 0f)
                {
                    container.Add(reagent, scooped.Litres[slot] * 1000f);
                }
            }

            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, Slosh, interactionEvent.Point, container.NetworkObject, false, 0.5f,
                    Random.Range(1.05f, 1.2f), 1f, 12f);
            }

            return false;
        }

        private static bool TryGetContainer(InteractionEvent interactionEvent, out SubstanceContainer container)
        {
            container = null;
            return interactionEvent.Source is IGameObjectProvider held && held.GameObject.TryGetComponent(out container);
        }
    }
}
