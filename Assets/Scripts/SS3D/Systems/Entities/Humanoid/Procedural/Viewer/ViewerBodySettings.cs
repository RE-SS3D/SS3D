using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The body's tunables (<see cref="ProceduralAnimationSettings"/>'s gait and body) as the viewer edits them. The settings are
    /// edited in place, as the Project Settings window does, since every body reads that one instance; what they were when last saved
    /// is kept beside them, so an edit counts as unsaved, can be reverted, and goes when the viewer does.
    /// </summary>
    internal sealed class ViewerBodySettings : IViewerDocument
    {
        private readonly ProceduralAnimationSettings _settings;
        private string _savedGait;
        private string _savedBody;

        internal ViewerBodySettings(ProceduralAnimationSettings settings)
        {
            _settings = settings;
            Remember();
        }

        public string Title => "body settings";

        internal ProceduralBodySettings Body => _settings.Body;

        internal bool Dirty => _settings != null && (JsonUtility.ToJson(_settings.Body) != _savedBody || JsonUtility.ToJson(_settings.Gait) != _savedGait);

        public int DirtyCount() => Dirty ? 1 : 0;

        public void SaveAll(List<string> failed) => Save();

        internal void Save()
        {
            ViewerAssets.Save(_settings);
            Remember();
        }

        public void Close() => Revert();

        /// <summary>The settings as last saved, in the instances the bodies read.</summary>
        internal void Revert()
        {
            if (Dirty)
            {
                JsonUtility.FromJsonOverwrite(_savedBody, _settings.Body);
                JsonUtility.FromJsonOverwrite(_savedGait, _settings.Gait);
            }
        }

        private void Remember()
        {
            if (_settings != null)
            {
                _savedBody = JsonUtility.ToJson(_settings.Body);
                _savedGait = JsonUtility.ToJson(_settings.Gait);
            }
        }
    }
}
