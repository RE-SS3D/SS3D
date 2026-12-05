using FishNet.Transporting;
using System.Collections.Generic;
using SS3D.Core.Behaviours;
using SS3D.Systems.Gamemodes;
using SS3D.Systems.GameModes.Events;
using TMPro;
using UnityEngine;

namespace SS3D.Systems.Gamemodes.UI
{
    public class GamemodeObjectivesView : NetworkActor
    {
        [SerializeField] private GamemodeObjectivePanelView _objectivePanelView;

        public override void OnStartClient()
        {
            base.OnStartClient();

            ClientManager.RegisterBroadcast<GamemodeObjectiveUpdatedMessage>(HandleGamemodeObjectiveUpdated);
        }

        public override void OnStopClient()
        {
            if (ClientManager != null)
            {
                ClientManager.UnregisterBroadcast<GamemodeObjectiveUpdatedMessage>(HandleGamemodeObjectiveUpdated);
            }

            base.OnStopClient();
        }

        private void HandleGamemodeObjectiveUpdated(GamemodeObjectiveUpdatedMessage m, Channel channel)
        {
            GamemodeObjective gamemodeObjective = m.Objective;

            _objectivePanelView.ProcessObjectiveUpdated(gamemodeObjective);
        }
    }
}