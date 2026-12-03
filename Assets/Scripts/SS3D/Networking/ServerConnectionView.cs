using DG.Tweening;
using FishNet;
using FishNet.Transporting;
using SS3D.Core;
using SS3D.Data.Messages;
using SS3D.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SS3D.Networking
{
    /// <summary>
    /// Displays the process of connecting to a server on ui elements
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("SS3D", "SS3D0004:Don't use uGUI or TextMeshPro", Justification = "Existing uGUI/TMP surface, grandfathered: replace it with UI Toolkit, don't extend it (AGENTS.md).")]
    public sealed class ServerConnectionView : MonoBehaviour
    {
        [Header("Loading Icon")]
        [SerializeField] private Transform _loadingIcon;
        [SerializeField] private Vector3 _loadingMovement = new(0, 0, -360);
        [SerializeField] private float _loadingIconAnimationDuration;

        [Header("Buttons")] 
        [SerializeField] private UiFade _buttonsUiFade;
        [SerializeField] private GameObject _buttons;
        [SerializeField] private Button _quitButton;
        [SerializeField] private Button _retryButton;
        
        [SerializeField] private TMP_Text _messageText;

        private bool _connectionFailed;
        
        private void Start()
        {
            ProcessConnectingToServer();
            Setup();
            SubscribeToEvents();
        }

        private void OnDestroy()
        {
            UnsubscribeFromEvents();
        }

        private void Setup()
        {
            UpdateMessageText(ApplicationMessages.Network.ConnectingToServer);
            _buttons.SetActive(false);                            
        }

        private void SubscribeToEvents()
        {
            _quitButton.onClick.AddListener(UnityEngine.Application.Quit);
            _retryButton.onClick.AddListener(OnRetryButtonPressed);

            InstanceFinder.ClientManager.OnClientConnectionState += HandleServerConnectionFailed;
        }

        private void UnsubscribeFromEvents()
        {
            _quitButton.onClick.RemoveListener(UnityEngine.Application.Quit);
            _retryButton.onClick.RemoveListener(OnRetryButtonPressed);

            if (InstanceFinder.ClientManager != null)
            {
                InstanceFinder.ClientManager.OnClientConnectionState -= HandleServerConnectionFailed;
            }
        }
        
        private void UpdateMessageText(string message)
        {
            _messageText.text = message;
        }

        // Loops the rotating animation using DOTween until we are ot connecting anymore
        private void ProcessConnectingToServer()
        {
            if (_connectionFailed)
            {
                return;
            }
            
            // loops the rotating animation
            _loadingIcon.DOLocalRotate(_loadingMovement, _loadingIconAnimationDuration, RotateMode.LocalAxisAdd).OnComplete(ProcessConnectingToServer).SetEase(Ease.Linear);
        }

        private void OnRetryButtonPressed()
        {
            _connectionFailed = false;
            _buttons.SetActive(false);
            _loadingIcon.gameObject.SetActive(true);
            UpdateMessageText(ApplicationMessages.Network.ConnectingToServer);

            ProcessConnectingToServer();

            if (SubSystems.TryGet(out NetworkSessionSubSystem session))
            {
                session.StartNetworkSession();
            }
        }
        
        private void HandleServerConnectionFailed(ClientConnectionStateArgs clientConnectionStateArgs)
        {
            if (clientConnectionStateArgs.ConnectionState != LocalConnectionState.Stopped)
            {
                return;
            }

            if (_buttons == null || _loadingIcon == null)
            {
                return;
            }

            _connectionFailed = true;
            _buttons.SetActive(true);
            _loadingIcon.gameObject.SetActive(false);
            _buttonsUiFade.ProcessFade();

            UpdateMessageText(ConnectionNotices.HasReason ? ConnectionNotices.LastReason : ApplicationMessages.Network.ConnectionFailed);
        }
    }
}
