using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Systems.Entities.Character;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Health;
using SS3D.Systems.Stamina;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;
using Coimbra;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;

namespace SS3D.Systems.Entities
{
    /// <summary>
    /// Base class for all humans
    /// </summary>
    public class Human : Entity
    {
        /// <summary>What a player leaves any body as (<see cref="MindSubSystem.ServerGhostize"/>).</summary>
        public GameObject Ghost;
        private bool _killStarted;

        // Set while Kill goes through the brain, which comes back to it.
        private bool _dyingByBrain;

        public override bool CanDie => !_killStarted;

        private readonly SyncVar<CharacterAppearance> _appearance = new();

        /// <summary>The player's lobby character this body was given (unset for a body with none, as a test dummy).</summary>
        public CharacterAppearance Appearance => _appearance.Value;

        protected override void OnAwake()
        {
            base.OnAwake();
            _appearance.OnChange += SyncAppearance;
        }

        /// <summary>
        /// Applies the player's lobby character. Server sets it once after spawn; observers apply
        /// morphs and styles locally. The server applies height too so its bone hit colliders match.
        /// </summary>
        public void SetAppearance(CharacterAppearance appearance)
        {
            if (this.RefuseOnClient()) return;
            _appearance.Value = appearance;
        }

        /// <summary>Re-applies body morphs after a worn mesh swap (clothes share the body's shape keys).</summary>
        public void ReapplyBodyMorphs()
        {
            if (!_appearance.Value.IsSet)
            {
                return;
            }

            HumanoidRigReferences rig = GetComponent<HumanoidRigReferences>();
            HumanoidMorphApplier.Apply(
                gameObject,
                _appearance.Value.Female,
                _appearance.Value.Breasts,
                _appearance.Value.Fat,
                _appearance.Value.Muscle,
                _appearance.Value.Jaw,
                _appearance.Value.Height,
                rig != null ? rig.ArmatureRoot : null);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();

            if (!IsServerInitialized)
            {
                ApplyAppearance();
            }
        }

        private void SyncAppearance(CharacterAppearance oldAppearance, CharacterAppearance newAppearance, bool asServer)
        {
            // Host: the server pass already applied it to this shared instance.
            if (!asServer && IsServerInitialized)
            {
                return;
            }

            ApplyAppearance();
        }

        private void ApplyAppearance()
        {
            if (!_appearance.Value.IsSet)
            {
                return;
            }

            IHumanoidStyleSource styles = HumanoidStyleSource.Current;
            HumanoidStyleApplier.ApplyFace(gameObject, _appearance.Value.SkinColor, _appearance.Value.EyeColor,
                styles?.GetEyebrowStyle(_appearance.Value.EyebrowStyle), _appearance.Value.EyebrowColor);
            if (styles != null)
            {
                HumanoidStyleApplier.Apply(
                    gameObject,
                    styles.GetHairStyle(_appearance.Value.HairStyle),
                    styles.GetBeardStyle(_appearance.Value.BeardStyle),
                    _appearance.Value.HairColor,
                    _appearance.Value.BeardColor);
            }

            // After the styles: the hair and beard just spawned follow the face too.
            ReapplyBodyMorphs();
            if (styles == null) return;

            // The hair was just respawned; a hat already worn has to hide the new one.
            if (TryGetComponent(out ClothesDisplayer clothes)) clothes.RefreshOcclusion();
        }

        /// <summary>
        /// Destroys all "human" components, such as Hands and HumanoidController. Also activates ragdoll
        /// </summary>
		[ObserversRpc(RunLocally = true)]
		private void RpcDestroyComponents(Entity originEntity)
		{
            // Instead of destroying components it should deactivate them.
			GameObject originEntityGameObject = originEntity.gameObject;
			originEntityGameObject.GetComponent<Hands>()?.Dispose(true);
			originEntityGameObject.GetComponent<HumanInventory>()?.Dispose(true);
            // CombatInteractionNetwork requires InteractionController, so Unity refuses to remove it.
            if (originEntityGameObject.TryGetComponent(out InteractionController interactions))
                interactions.enabled = false;
			originEntityGameObject.GetComponent<StaminaController>()?.Dispose(true);
			originEntityGameObject.GetComponent<HumanoidController>()?.Dispose(true);
            originEntityGameObject.GetComponent<HumanoidLivingController>()?.Dispose(true);
            // TODO: Optimize these GetComponents, this is a temporary solution.
        }

        /// <summary>
        /// Server: the body dies, and a player in it leaves it as a ghost. A living body dies by its brain, the one death
        /// trigger (health.md), which calls this again: its health shows the death too.
        /// </summary>
        public override void Kill()
        {
            if (this.RefuseOnClient()) return;
            if (_killStarted)
            {
                return;
            }

            if (!_dyingByBrain && TryGetComponent(out HumanHealthController health) && health.IsServerInitialized
                && health.Snapshot.State != HealthState.Dead)
            {
                _dyingByBrain = true;
                try
                {
                    health.ForceBrainDeath();
                }
                finally
                {
                    _dyingByBrain = false;
                }

                return;
            }

            _killStarted = true;
            LogDeath();

            // Close the dead player's storage panels while the body still has its owner, so the close reaches them.
            CloseStoragePanels();

            // Whether or not anyone is in it: an empty body otherwise stays standing, with kinematic bones.
            if (TryGetComponent(out Ragdoll ragdoll))
            {
                ragdoll.ServerDeathRagdoll();
            }

            if (ServerLeaveAsGhost())
            {
                RpcDestroyComponents(this);
            }

            _killStarted = !HasMind;
        }

        public override bool TryServerGib(out string refusal) =>
            HumanGibbing.TryServerGib(GetComponent<HumanHealthController>(), out refusal);

        public override bool TryServerDust(out string refusal) =>
            HumanDusting.TryServerDust(GetComponent<HumanHealthController>(), out refusal);

        /// <summary>
        /// Server: one structured line per death, so a playtest's deaths line up with whatever broke around them
        /// (a body that died with a storage panel open threw every frame afterwards, 2026-12-05).
        /// </summary>
        private void LogDeath()
        {
            Player player = HasMind ? Mind.player.Value : null;
            int openPanels = TryGetComponent(out ContainerViewer viewer) ? viewer.DisplayedContainerCount : 0;
            Log.Information(this, "Death of {character} ({ckey}) at {position}, {openPanels} storage panels open",
                Logs.ServerOnly, HasMind ? Mind.DisplayName : name, player != null ? player.Ckey : "no player",
                transform.position, openPanels);
        }

        /// <summary>Server: a body losing its hands can reach no container.</summary>
        private void CloseStoragePanels()
        {
            if (IsServerInitialized && TryGetComponent(out ContainerViewer viewer))
            {
                viewer.CloseAllContainerUI();
            }
        }
    }
}
