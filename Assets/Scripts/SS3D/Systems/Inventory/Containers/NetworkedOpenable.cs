#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Interactions;
using UnityEngine;
using UnityEngine.Serialization;

namespace SS3D.Systems.Inventory.Containers
{
    // This handle networking for an Openable object, openable meaning having an animation opening the object.
    //It allows the open/close state of the object to be synchronized and the animation to be fired
    //on all observers when updating the open/close state.
    public class NetworkedOpenable : InteractionTargetNetworkBehaviour
    {
        protected Animator Animator;
        private static readonly int OpenAnimation = Animator.StringToHash("Open");

        private readonly SyncVar<bool> _openState = new();

        [FormerlySerializedAs("OpenIcon")] [SerializeField] protected Sprite OverrideOpenIcon;

        protected override void OnAwake()
        {
            base.OnAwake();
            _openState.OnChange += SyncOpenState;
        }
        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            OpenInteraction openInteraction = new()
            {
                Icon = OverrideOpenIcon
            };
            openInteraction.OnOpenStateChanged += OpenStateChanged;

            return new IInteraction[] { openInteraction };
        }

        public bool IsOpen()
        {
            return _openState.Value;
        }

        protected override void OnStart()
        {
            base.OnStart();
            Animator = GetComponent<Animator>();
        }

        protected virtual void OpenStateChanged(object sender, bool e)
        {
            OpenAllOpenables(sender, e);

            // SyncVar is server-authoritative; clients apply via SyncOpenState OnChange.
            // NetworkObject first — IsServer NREs when _networkObjectCache is null (EditMode).
            if (NetworkObject == null || !NetworkObject.IsSpawned || IsServerInitialized)
            {
                _openState.Value = e;
            }

            if (Animator != null)
            {
                Animator.SetBool(OpenAnimation, e);
            }
        }

        /// <summary>
        /// On game objects with a single open animation but multiple containers depending on it,
        /// this method assures us that when the animation is fired, all NetworkedOpenable scripts are updated.
        /// </summary>
        private void OpenAllOpenables(object sender, bool e)
        {
            NetworkedOpenable[] openables = gameObject.GetComponents<NetworkedOpenable>();

            // If this is the top NetworkedOpenable in the inspector, tell the others to open too.
            if (openables[0] != this)
            {
                return;
            }

            for (int i = 1; i < openables.Length; i++)
            {
                openables[i].OpenStateChanged(sender, e);
            }
        }

        [Server]
        public void SetOpenState(bool e)
        {
            _openState.Value = e;
            UpdateAnimator();
        }

        protected virtual void SyncOpenState(bool oldVal, bool newVal, bool asServer)
        {
            UpdateAnimator();
        }

        private void UpdateAnimator()
        {
            // Storage that never moves (a locker's, whose door is its own) has none.
            if (Animator != null)
            {
                Animator.SetBool(OpenAnimation, _openState.Value);
            }
        }
    }
}