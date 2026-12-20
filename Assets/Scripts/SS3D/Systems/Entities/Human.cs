#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Systems.Entities.Character;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Stamina;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;
using Coimbra;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Entities.Observing;

namespace SS3D.Systems.Entities
{
    /// <summary>
    /// Base class for all humans
    /// </summary>
    public class Human : Entity
    {
        // prefab for the ghost 
		public GameObject Ghost;
		private GameObject _spawnedGhost;
        private bool _killStarted;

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
        [Server]
        public void SetAppearance(CharacterAppearance appearance)
        {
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

            ReapplyBodyMorphs();

            IHumanoidStyleSource styles = HumanoidStyleSource.Current;
            HumanoidStyleApplier.ApplyFace(gameObject, _appearance.Value.SkinColor, _appearance.Value.EyeColor,
                styles?.GetEyebrowStyle(_appearance.Value.EyebrowStyle), _appearance.Value.EyebrowColor);
            if (styles == null) return;

            HumanoidStyleApplier.Apply(
                gameObject,
                styles.GetHairStyle(_appearance.Value.HairStyle),
                styles.GetBeardStyle(_appearance.Value.BeardStyle),
                _appearance.Value.HairColor,
                _appearance.Value.BeardColor);
            // The hair was just respawned; a hat already worn has to hide the new one.
            if (TryGetComponent(out ClothesDisplayer clothes)) clothes.RefreshOcclusion();
        }

        /// <summary>
		/// On death, the player should become a ghost.
		/// </summary>
		[Server]
		private void BecomeGhost(GameObject player, GameObject ghost)
		{
			Entity originEntity = player.GetComponent<Entity>();
			Entity ghostEntity = ghost.GetComponent<Entity>();

            // Presentation is already Dead — Kill() applies it before mind-swap / component
            // dispose. Ragdoll owns replicated BodyPresentationState.
            MindSubSystem mindSystem = SubSystems.Get<MindSubSystem>();
            mindSystem.SwapMinds(originEntity, ghostEntity);

            RpcUpdateGhostPosition(originEntity, ghostEntity);
            RpcDestroyComponents(originEntity);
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
		/// Put Ghost at the same place as the deceased player.
		/// </summary>
		[ObserversRpc(RunLocally = true)]
		private void RpcUpdateGhostPosition(Entity originEntity, Entity ghostEntity)
		{
            // Living clients never observe the ghost (GhostObserverCondition), so it resolves to null there.
            if (ghostEntity == null || originEntity == null)
            {
                return;
            }

			ghostEntity.Transform.SetPositionAndRotation(originEntity.Transform.position, originEntity.Transform.rotation);
        }

		/// <summary>
		/// Kill a player, instantiating a ghost.
		/// </summary>
		[Server]
		public override void Kill()
		{
            if (_killStarted)
            {
                return;
            }

            _killStarted = true;
            LogDeath();

            // Close the dead player's storage panels while the body still has its owner, so the close reaches them.
            CloseStoragePanels();

            // Death presentation must not depend on the ghost hand-off. Mindless bodies (combat
            // dummies) are never in EntitySubSystem's spawned-player list, so TryTransferEntity
            // fails for them and the corpse would otherwise stay standing with kinematic bones.
            if (TryGetComponent(out Ragdoll ragdoll))
            {
                ragdoll.ServerDeathRagdoll();
            }

            if (Mind == null || Mind == Mind.Empty)
            {
                // No player to transfer into a ghost — the body stays behind as a corpse.
                return;
            }

            // The ghost takes the mind away, so the corpse keeps whose it was for the ghost jump list.
            Player owner = Mind.player.Value;
            string characterName = Mind.DisplayName;
            // Made where the body is, not at the prefab's origin: the camera retargets to the ghost the moment the mind
            // swaps, before BecomeGhost's position RPC lands, and glides over from where it looked to wherever the
            // ghost is then. A ghost still at the world's origin sent the view across the station and back.
            _spawnedGhost = Instantiate(Ghost, transform.position, transform.rotation);
			EntitySubSystem entitySystem = SubSystems.Get<EntitySubSystem>();
			if(entitySystem.TryTransferEntity(GetComponentInParent<Entity>(), _spawnedGhost.GetComponent<Entity>()))
            {
                ServerManager.Spawn(_spawnedGhost);
                BecomeGhost(gameObject, _spawnedGhost);
                CorpseOwner.Mark(gameObject, owner, characterName);
                entitySystem.RecordPlayerDeath(GetComponentInParent<Entity>(), _spawnedGhost.GetComponent<Entity>());
            }
            else
            {
                _spawnedGhost.Dispose(true);
                _spawnedGhost = null;
                _killStarted = false;
            }
		}

        /// <summary>
        /// Server: one structured line per death, so a playtest's deaths line up with whatever broke around them
        /// (a body that died with a storage panel open threw every frame afterwards, 2026-12-05).
        /// </summary>
        private void LogDeath()
        {
            bool hasMind = Mind != null && Mind != Mind.Empty;
            Player player = hasMind ? Mind.player.Value : null;
            int openPanels = TryGetComponent(out ContainerViewer viewer) ? viewer.DisplayedContainerCount : 0;
            Log.Information(this, "Death of {character} ({ckey}) at {position}, {openPanels} storage panels open",
                Logs.ServerOnly, hasMind ? Mind.DisplayName : name, player != null ? player.Ckey : "no player",
                transform.position, openPanels);
        }

        public override void DeactivateComponents()
        {
            CloseStoragePanels();
            RpcDestroyComponents(this);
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
