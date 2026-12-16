using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The actions the procedural animator plays (swings, and later throws, reaches and the reload), each named after the
    /// Animator state it was captured from. Data only: the procedural viewer captures them from the Animator-driven
    /// Human (re-capture there). Stances stay in the <see cref="HumanoidKeyPoseLibrary"/>. An action can also have an
    /// <see cref="ActionClip"/> of the same name: its arms as editable keys, which the body plays in place of the take's arms.
    /// </summary>
    [CreateAssetMenu(menuName = "SS3D/Entities/Humanoid Action Library", fileName = "HumanoidActionLibrary")]
    public sealed class HumanoidActionLibrary : ScriptableObject
    {
        [SerializeField] private List<HumanoidAction> _actions = new();
        [SerializeField] private List<ActionClip> _clips = new();

        public IReadOnlyList<HumanoidAction> Actions => _actions;

        public IReadOnlyList<ActionClip> Clips => _clips;

        /// <summary>The clip played over the take named <paramref name="actionName"/>, when it has one with keys.</summary>
        public bool TryGetClip(string actionName, out ActionClip clip)
        {
            foreach (ActionClip candidate in _clips)
            {
                if (candidate != null && candidate.Name == actionName && candidate.Arm != null && candidate.Arm.Keys.Count >= 2)
                {
                    clip = candidate;
                    return true;
                }
            }

            clip = null;
            return false;
        }

        /// <summary>Replaces the clip of the same name, or adds it.</summary>
        public void SetClip(ActionClip clip)
        {
            for (int i = 0; i < _clips.Count; i++)
            {
                if (_clips[i] != null && _clips[i].Name == clip.Name)
                {
                    _clips[i] = clip;
                    return;
                }
            }

            _clips.Add(clip);
        }

        /// <summary>Drops the clip named <paramref name="actionName"/>: the take plays as captured again.</summary>
        public bool RemoveClip(string actionName)
        {
            return _clips.RemoveAll(clip => clip != null && clip.Name == actionName) > 0;
        }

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
