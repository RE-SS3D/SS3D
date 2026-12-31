using System;
using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The seat poses as the Objects mode edits them, by pose id: the draft shown, what the seat pose library has, and the starting
    /// pose of an id that has nothing saved. The library changes only on a save.
    /// </summary>
    internal sealed class ViewerSeatDrafts : IViewerDocument
    {
        private readonly Dictionary<string, ViewerSeatPose> _drafts = new();
        private readonly Dictionary<string, ViewerSeatPose> _saved = new();
        private readonly Dictionary<string, ViewerSeatPose> _fresh = new();
        private readonly Func<SeatPoseLibrary> _library;
        private readonly Func<string, int> _seatsUsing;
        private readonly Action<string, ViewerStatusKind> _say;

        internal ViewerSeatDrafts(Func<SeatPoseLibrary> library, Func<string, int> seatsUsing, Action<string, ViewerStatusKind> say)
        {
            _library = library;
            _seatsUsing = seatsUsing;
            _say = say;
        }

        public string Title => "seat poses";

        internal bool Has(string poseId) => _drafts.ContainsKey(poseId);

        internal bool IsSaved(string poseId) => _saved.ContainsKey(poseId);

        /// <summary>The pose being edited, or null when the id has not been shown yet.</summary>
        internal ViewerSeatPose Of(string poseId) => _drafts.TryGetValue(poseId, out ViewerSeatPose pose) ? pose : null;

        /// <summary>The starting pose, or null.</summary>
        internal ViewerSeatPose FreshOf(string poseId) => _fresh.TryGetValue(poseId, out ViewerSeatPose pose) ? pose : null;

        /// <summary>What a revert goes back to: what is saved, else the starting pose.</summary>
        internal ViewerSeatPose BaselineOf(string poseId) => _saved.TryGetValue(poseId, out ViewerSeatPose saved) ? saved : FreshOf(poseId);

        /// <summary>The draft becomes <paramref name="pose"/>, which is the caller's to give away (not one kept elsewhere).</summary>
        internal void Put(string poseId, ViewerSeatPose pose) => _drafts[poseId] = pose;

        /// <summary>The id is shown for the first time: its draft is what is saved, else <paramref name="fresh"/>.</summary>
        internal void Start(string poseId, ViewerSeatPose fresh)
        {
            _fresh[poseId] = fresh;
            SeatPoseLibrary library = _library();
            if (library != null && library.TryGet(poseId, out HumanoidKeyPose saved))
            {
                _saved[poseId] = ViewerSeatPose.From(saved, fresh);
            }

            _drafts[poseId] = BaselineOf(poseId).Clone();
        }

        internal bool IsDirty(string poseId)
        {
            ViewerSeatPose draft = Of(poseId);
            return draft != null && !(BaselineOf(poseId) is { } baseline && draft.Same(baseline));
        }

        /// <summary>How many pose ids have unsaved edits.</summary>
        public int DirtyCount()
        {
            int count = 0;
            foreach (string poseId in _drafts.Keys)
            {
                count += IsDirty(poseId) ? 1 : 0;
            }

            return count;
        }

        /// <summary>Every pose id with unsaved edits.</summary>
        public void SaveAll(List<string> failed)
        {
            foreach (string poseId in new List<string>(_drafts.Keys))
            {
                if (IsDirty(poseId) && !TrySave(poseId, out string error))
                {
                    failed.Add($"the {poseId} seat pose: {error}");
                }
            }
        }

        public void Close()
        {
        }

        internal bool Save(string poseId)
        {
            if (!TrySave(poseId, out string error))
            {
                _say($"Not saved: {error}", ViewerStatusKind.Error);
                return false;
            }

            _say($"Saved the {poseId} seat pose ({_seatsUsing(poseId)} seat(s) sit in it).", ViewerStatusKind.Ok);
            return true;
        }

        private bool TrySave(string poseId, out string error)
        {
            SeatPoseLibrary library = _library();
            if (library == null)
            {
                error = "ProceduralAnimationSettings has no Seat Poses library.";
                return false;
            }

            ViewerSeatPose draft = _drafts[poseId];
            library.SetPose(draft.ToKeyPose(poseId));
            ViewerAssets.Save(library);
            _saved[poseId] = draft.Clone();
            error = null;
            return true;
        }
    }
}
