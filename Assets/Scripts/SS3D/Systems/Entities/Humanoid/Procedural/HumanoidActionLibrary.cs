using System;
using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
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

        // Clips the procedural viewer is editing, played in place of the saved ones (null: the take's arms) and never saved.
        [NonSerialized] private Dictionary<string, ActionClip> _previews;
        // The held item gestures' takes (a drink's, a hug's), which move nothing: their clips are all of them.
        [NonSerialized] private Dictionary<string, HumanoidAction> _still;

        public IReadOnlyList<HumanoidAction> Actions => _actions;

        public IReadOnlyList<ActionClip> Clips => _clips;

        /// <summary>
        /// The clip played over the take named <paramref name="actionName"/>, when it has one with keys: the one being edited in the
        /// viewer (<see cref="Preview"/>) while there is one, else the saved one.
        /// </summary>
        public bool TryGetClip(string actionName, out ActionClip clip)
        {
            if (_previews != null && actionName != null && _previews.TryGetValue(actionName, out ActionClip preview))
            {
                clip = Playable(preview) ? preview : null;
                return clip != null;
            }

            return TryGetSavedClip(actionName, out clip);
        }

        /// <summary>The saved clip of the take named <paramref name="actionName"/>, whatever is being edited.</summary>
        public bool TryGetSavedClip(string actionName, out ActionClip clip)
        {
            foreach (ActionClip candidate in _clips)
            {
                if (candidate != null && candidate.Name == actionName && Playable(candidate))
                {
                    clip = candidate;
                    return true;
                }
            }

            clip = null;
            return false;
        }

        /// <summary>
        /// Plays <paramref name="clip"/> for <paramref name="actionName"/> in place of the saved clip (null: the take's arms) until
        /// <see cref="EndPreviews"/>. In memory only: saving the asset keeps the saved clips, so an edit reaches it only through
        /// <see cref="SetClip"/>.
        /// </summary>
        public void Preview(string actionName, ActionClip clip)
        {
            _previews ??= new Dictionary<string, ActionClip>();
            _previews[actionName] = clip;
        }

        /// <summary>Every clip plays as saved again.</summary>
        public void EndPreviews() => _previews?.Clear();

        // Every arm: a clip that can't be built leaves its take playing.
        private static bool Playable(ActionClip clip)
        {
            if (clip == null || clip.Arms.Count == 0)
            {
                return false;
            }

            for (int i = 0; i < clip.Arms.Count; i++)
            {
                if (!clip.Arms[i].Playable)
                {
                    return false;
                }
            }

            return true;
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

            return TryGetStill(actionName, out action);
        }

        private bool TryGetStill(string actionName, out HumanoidAction action)
        {
            action = null;
            if (actionName == null)
            {
                return false;
            }

            _still ??= new Dictionary<string, HumanoidAction>();
            if (_still.TryGetValue(actionName, out action))
            {
                return true;
            }

            if (!HeldItemGestures.TryGetLength(actionName, out float seconds))
            {
                return false;
            }

            _still[actionName] = action = Still(actionName, seconds);
            return true;
        }

        private static HumanoidAction Still(string actionName, float length) => new(actionName, length, ActionBodyPart.UpperBody, 0.2f,
            length - 0.2f, 0.25f, Array.Empty<string>(), null, new[] { new ActionKey(), new ActionKey { Time = length } });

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
