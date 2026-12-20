using SS3D.Systems.Abilities;
using SS3D.Systems.Inventory.Containers;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// An item that puts a switch on the ability bar while the body carries it: in a hand, a pocket, on the belt or worn,
    /// never inside a bag (<c>main-hud.md</c> §8a, <c>abilities.md</c>). The body's <c>CarriedAbilities</c> finds it,
    /// draws its slot and sends the switch to the server, which calls <see cref="ServerToggleAbility"/>.
    /// </summary>
    public interface ICarriedAbilityProvider
    {
        /// <summary>The slot's icon and name.</summary>
        AbilityDefinition AbilityDefinition { get; }

        /// <summary>Whether the switch is on: the slot draws green.</summary>
        bool IsAbilityOn { get; }

        /// <summary>Whether, held in a container of this type on the body, the item offers its switch.</summary>
        bool OffersAbilityIn(ContainerType type);

        /// <summary>Server only: flips the switch, after the body's checks.</summary>
        void ServerToggleAbility();
    }
}
