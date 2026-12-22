using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Screens;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Freezes player-control behaviours on a mindless Human used as a combat/interaction test dummy.
    /// Added at spawn time — do not put on <c>Human.prefab</c>.
    /// </summary>
    public sealed class CombatDummyBootstrap : MonoBehaviour
    {
        private Ragdoll _ragdoll;
        private HumanoidLivingController[] _livingControllers;
        private Entity _entity;

        public void ConfigureAsDummy()
        {
            _entity = GetComponent<Entity>();
            _entity.OnMindChanged += HandleMindChanged;
            _ragdoll = GetComponentInChildren<Ragdoll>(true);
            _livingControllers = GetComponentsInChildren<HumanoidLivingController>(true);
            SetBehavioursInChildren<HumanoidLivingController>(false);
            SetBehavioursInChildren<InteractionController>(false);
            SetBehavioursInChildren<HumanoidCombatController>(false);
            SetBehavioursInChildren<CameraFollow>(false);

            // Keep upright: stop physics from knocking the empty body over.
            foreach (Rigidbody body in GetComponentsInChildren<Rigidbody>(true))
            {
                if (body == null)
                {
                    continue;
                }

                // Only a body physics still moves takes a velocity; setting one on a kinematic body logs a warning.
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }

                body.isKinematic = true;
            }

            gameObject.name = "CombatDummy";
        }

        /// <summary>
        /// Equips the Phase 5 armor test piece so absorption can be verified without manual give/equip.
        /// </summary>
        public void EquipArmorTestLoadout()
        {
            if (!TryGetComponent(out HumanInventory inventory))
            {
                inventory = GetComponentInChildren<HumanInventory>();
            }

            if (inventory == null)
            {
                return;
            }

            if (!inventory.TryGetTypeContainer(ContainerType.Jumpsuit, 0, out AttachedContainer jumpsuitSlot))
            {
                return;
            }

            if (jumpsuitSlot.ItemCount > 0)
            {
                return;
            }

            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            items.SpawnItemInContainer(Items.JumpsuitSecurity, jumpsuitSlot);
        }

        private void OnDestroy()
        {
            if (_entity != null)
            {
                _entity.OnMindChanged -= HandleMindChanged;
            }
        }

        /// <summary>A player put in a dummy moves it like any person: on a host, what froze it froze their controls too.</summary>
        private void HandleMindChanged(Mind mind)
        {
            if (mind == null)
            {
                return;
            }

            SetBehavioursInChildren<InteractionController>(true);
            SetBehavioursInChildren<HumanoidCombatController>(true);
            SetBehavioursInChildren<HumanoidLivingController>(true);
            Destroy(this);
        }

        private void LateUpdate()
        {
            // Standing up from a knockdown (taser, shove, blast) re-enables the living controller.
            // Freeze it again so the dummy stays a dummy once it is upright.
            if (_ragdoll == null || _ragdoll.IsKnockedDown || _ragdoll.IsGettingUp)
            {
                return;
            }

            foreach (HumanoidLivingController controller in _livingControllers)
            {
                if (controller != null && controller.enabled)
                {
                    controller.enabled = false;
                }
            }
        }

        private void SetBehavioursInChildren<T>(bool enabled) where T : Behaviour
        {
            T[] behaviours = GetComponentsInChildren<T>(true);
            for (int i = 0; i < behaviours.Length; i++)
            {
                if (behaviours[i] != null)
                {
                    behaviours[i].enabled = enabled;
                }
            }
        }
    }
}
