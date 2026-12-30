using System;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Systems.Entities.Character;
using UnityEngine;

namespace SS3D.UI.Lobby
{
    /// <summary>
    /// Takes the switcher portraits of characters that aren't on the lobby's stage, one after another, so none waits as a
    /// silhouette until it is picked. It has a small booth of its own beside the stage's, there only while portraits are
    /// waiting: dressing the stage's own body for each would show, and a replaced hairstyle stays until the frame ends.
    /// <see cref="LobbyCharacterPreview"/> owns it.
    /// </summary>
    [ProcessScoped("the lobby preview rig, reused between sessions")]
    public sealed class LobbyPortraitStudio
    {
        /// <summary>A portrait is a fifth of the frame's height, 128 px shown.</summary>
        private const int TextureHeight = 1024;

        /// <summary>Beside the stage's booth, out of its camera's view.</summary>
        private static readonly Vector3 Offset = new(50f, 0f, 0f);

        private readonly GameObject _humanPrefab;
        private readonly Action<CharacterPreviewBooth, SavedCharacter> _dress;
        private readonly Func<string, RenderTexture> _targetOf;
        private readonly Action _finished;
        private readonly List<SavedCharacter> _waiting = new();
        private CharacterPreviewBooth _booth;
        private SavedCharacter _posed;
        private int _posedFrame;

        /// <param name="humanPrefab">The body to dress; null takes no portraits.</param>
        /// <param name="dress">Gives a booth's body a character's look and clothes.</param>
        /// <param name="targetOf">The texture a character's portrait goes into.</param>
        /// <param name="finished">Every waiting portrait was taken.</param>
        public LobbyPortraitStudio(GameObject humanPrefab, Action<CharacterPreviewBooth, SavedCharacter> dress,
            Func<string, RenderTexture> targetOf, Action finished)
        {
            _humanPrefab = humanPrefab;
            _dress = dress;
            _targetOf = targetOf;
            _finished = finished;
        }

        /// <summary>Takes this character's portrait, again if it was already waiting.</summary>
        public void Queue(SavedCharacter character)
        {
            if (_humanPrefab == null) return;
            Forget(character.Id);
            _waiting.Add(character);
        }

        public void Forget(string id)
        {
            _waiting.RemoveAll(character => character.Id == id);
            if (_posed != null && _posed.Id == id) _posed = null;
        }

        /// <summary>Takes the booth down; what is waiting is taken when <see cref="Tick"/> runs again.</summary>
        public void Close()
        {
            _posed = null;
            if (_booth == null) return;
            _booth.DisposeBooth();
            _booth = null;
        }

        public void Tick()
        {
            if (_waiting.Count == 0)
            {
                Close();
                return;
            }

            if (_booth == null) Open();
            SavedCharacter next = _waiting[0];
            if (_posed != next)
            {
                _dress(_booth, next);
                _posed = next;
                _posedFrame = Time.frameCount;
                return;
            }

            // The booth's camera renders at the end of a frame: one full frame after dressing.
            if (Time.frameCount <= _posedFrame + 1) return;
            _booth.TryCapturePortrait(_targetOf(next.Id));
            _waiting.RemoveAt(0);
            if (_waiting.Count == 0) _finished();
        }

        private void Open()
        {
            GameObject host = new("CharacterPortraitBooth");
            SessionScope.KeepAcrossScenes(host, typeof(LobbyPortraitStudio));
            _booth = host.AddComponent<CharacterPreviewBooth>();
            _booth.Initialize(_humanPrefab, Offset, TextureHeight);
            _booth.SetUnlit(true);
        }
    }
}
