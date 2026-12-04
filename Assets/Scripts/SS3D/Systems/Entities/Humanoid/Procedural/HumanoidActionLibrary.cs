using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The actions the procedural animator plays (swings, and later throws, reaches and the reload), each named after the
    /// Animator state it was captured from. Data only: the procedural viewer captures them from the Animator-driven
    /// Human (re-capture there). Stances stay in the <see cref="HumanoidKeyPoseLibrary"/>.
    /// </summary>
    [CreateAssetMenu(menuName = "SS3D/Entities/Humanoid Action Library", fileName = "HumanoidActionLibrary")]
    public sealed class HumanoidActionLibrary : ScriptableObject
    {
        [SerializeField] private List<HumanoidAction> _actions = new();

        public IReadOnlyList<HumanoidAction> Actions => _actions;

        public bool TryGet(string actionName, out HumanoidAction action)
        {
            foreach (HumanoidAction candidate in _actions)
            {
                if (candidate != null && candidate.Name == actionName)
                {
                    action = candidate;
                    return true;
                }
            }

            action = null;
            return false;
        }

        /// <summary>Replaces the action of the same name, or adds it; the others stay.</summary>
        public void SetAction(HumanoidAction action)
        {
            for (int i = 0; i < _actions.Count; i++)
            {
                if (_actions[i] != null && _actions[i].Name == action.Name)
                {
                    _actions[i] = action;
                    return;
                }
            }

            _actions.Add(action);
        }
    }
}
