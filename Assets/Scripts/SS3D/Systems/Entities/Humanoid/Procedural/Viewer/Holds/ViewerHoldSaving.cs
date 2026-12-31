using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Saving in the Item holds mode. An item's grips and hold style go into its prefab; its throw, point and dual-wield
    /// grips and its own hand poses go into the viewer's working copy of the held item poses, and that item's entries from
    /// there into the asset (its combat grips are the copy's own, already changed). A hold style's preset goes into the hold
    /// guide file. Ctrl+S and the panel's SAVE save what the open tab edits; SAVE ALL saves everything unsaved.
    /// </summary>
    internal sealed class ViewerHoldSaving : IViewerDocument
    {
        private readonly ViewerHoldSetup _setup;
        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerHoldSaving(ViewerHoldSetup setup)
        {
            _setup = setup;
            _viewer = setup.Viewer;
        }

        public string Title => "item holds";

        /// <summary>Something the open tab edits is unsaved (the panel's SAVE lights up).</summary>
        internal bool CurrentDirty => _setup.Target.Tab switch
        {
            ViewerHoldTab.Grip => GripTabDirty,
            _ => _setup.Poses.Dirty || _setup.Edit is { PastedAll: true },
        };

        /// <summary>Something on the Grip tab is unsaved: the item's grips, or (moving it with its hand) its own carry arm, which the item's edit holds too.</summary>
        internal bool GripTabDirty => _setup.Edit != null && _setup.Edit.Dirty;

        /// <summary>
        /// Ctrl+S and the panel's SAVE: saves what the open tab edits. The Grip tab saves the item (its grips and hand poses); the
        /// Hand pose tab saves the pose it shows: the hold style's preset, or the item's own pose in the hold shown, alone.
        /// </summary>
        internal void SaveCurrent()
        {
            ViewerHoldTarget target = _setup.Target;
            if (target.Tab != ViewerHoldTab.Pose || _setup.Edit is { PastedAll: true })
            {
                SaveGripTab();
            }
            else if (target.PoseShared)
            {
                SavePose();
            }
            else
            {
                SaveSituationPose();
            }
        }

        /// <summary>The Grip tab's SAVE: the item's grips and its own carry arm, which are one item's edit.</summary>
        internal void SaveGripTab()
        {
            if (_setup.Edit != null)
            {
                Save(_setup.Edit);
            }
        }

        /// <summary>Writes one item's grips and hold style into its prefab, and its other holds into the held item poses asset.</summary>
        internal bool Save(ViewerHoldEdit edit)
        {
            bool prefab = edit.PrefabDirty;
            bool library = LibraryDirty(edit);
            if (!prefab && !library)
            {
                _setup.Say($"{edit.Name} has nothing unsaved.", ViewerStatusKind.Info);
                return true;
            }

            if (!TrySave(edit, prefab, library, out string error))
            {
                _setup.Say($"Not saved: {error}", ViewerStatusKind.Error);
                return false;
            }

            _setup.Say(prefab
                ? $"Saved {edit.Name}. FishNet may also have rewritten its PrefabId: commit that too."
                : $"Saved {edit.Name}'s grips into the held item poses asset.", ViewerStatusKind.Ok);
            return true;
        }

        private bool TrySave(ViewerHoldEdit edit, bool prefab, bool library, out string error)
        {
            error = null;
            if (library && !SaveLibrary(edit, out error))
            {
                return false;
            }

            if (prefab)
            {
                ViewerItemCatalog.Entry entry = _setup.Bench.Catalog.Find(edit.Prefab);
                string path = entry != null ? entry.Path : UnityEditor.AssetDatabase.GetAssetPath(edit.Prefab);
                if (!ViewerHoldPrefabs.Save(path, edit, out error))
                {
                    return false;
                }
            }

            edit.Reload();
            edit.RememberAllCombat();
            if (edit == _setup.Edit)
            {
                _setup.RefreshStyle();
            }

            return true;
        }

        /// <summary>
        /// Writes the item's throw and point grips and its hand poses into the viewer's working copy of the held item poses (its
        /// combat grips are the copy's own, already changed), then that item's entries into the asset, and saves it.
        /// </summary>
        private bool SaveLibrary(ViewerHoldEdit edit, out string error)
        {
            error = null;
            HeldItemPoseLibrary library = _viewer.HeldItemPoses;
            if (library == null || _viewer.PoseStore == null)
            {
                error = "the viewer has no held item poses asset";
                return false;
            }

            edit.WriteOwnGrips(library);
            if (edit.DualDirty)
            {
                if (edit.DualIsDefault)
                {
                    library.RemoveDualWield(edit.Prefab);
                }
                else
                {
                    library.SetDualWield(edit.Prefab, edit.DualCustom, edit.DualOffset);
                }
            }

            for (int situation = 0; situation < ViewerHoldEdit.Situations; situation++)
            {
                for (int other = 0; other < 2; other++)
                {
                    HeldItemSituation held = (HeldItemSituation)situation;
                    if (!edit.HandPoseDirty(held, other == 1))
                    {
                        continue;
                    }

                    HoldGuide.Pose pose = edit.HandPoseOf(held, other == 1);
                    if (pose != null && pose.Bones.Length > 0)
                    {
                        library.SetHandPose(edit.Prefab, held, other == 1, pose);
                    }
                    else
                    {
                        library.RemoveHandPose(edit.Prefab, held, other == 1);
                    }
                }
            }

            // The working copy now has all of this item's holds; only this item's go into the asset.
            return _viewer.PoseStore.SaveItem(edit.Prefab, out error);
        }

        /// <summary>Writes the item's own hand pose in the hold shown into the held item poses asset; its other unsaved edits stay unsaved.</summary>
        internal bool SaveSituationPose()
        {
            ViewerHoldTarget target = _setup.Target;
            ViewerHoldEdit edit = _setup.Edit;
            if (edit == null || target.Situation is not { } situation)
            {
                return false;
            }

            bool secondary = target.EditsOtherHandPose;
            string name = ViewerHoldPoseEditor.SituationName(situation);
            if (!edit.HandPoseDirty(situation, secondary))
            {
                _setup.Say($"The {name} hand pose has nothing unsaved.", ViewerStatusKind.Info);
                return true;
            }

            HeldItemPoseLibrary library = _viewer.HeldItemPoses;
            if (library == null || _viewer.PoseStore == null)
            {
                _setup.Say("Not saved: the viewer has no held item poses asset.", ViewerStatusKind.Error);
                return false;
            }

            HoldGuide.Pose pose = edit.HandPoseOf(situation, secondary);
            if (pose != null && pose.Bones.Length > 0)
            {
                library.SetHandPose(edit.Prefab, situation, secondary, pose);
            }
            else
            {
                library.RemoveHandPose(edit.Prefab, situation, secondary);
            }

            if (!_viewer.PoseStore.SaveHandPose(edit.Prefab, situation, secondary, out string error))
            {
                _setup.Say($"Not saved: {error}", ViewerStatusKind.Error);
                return false;
            }

            edit.MarkHandPoseSaved(situation, secondary);
            _setup.Say($"Saved {edit.Name}'s {name} hand pose.", ViewerStatusKind.Ok);
            return true;
        }

        /// <summary>Writes the edited hand poses into the hold guide file, which the game reads the next time it starts.</summary>
        internal bool SavePose()
        {
            if (!_setup.Bench.HandPoses.Save(out string error))
            {
                _setup.Say($"Not saved: {error}", ViewerStatusKind.Error);
                return false;
            }

            _setup.Say("Saved the preset in the hold guide. Every item held that way that sets no pose of its own has it.", ViewerStatusKind.Ok);
            return true;
        }

        /// <summary>Saves every item with unsaved edits, and the hand poses when they have some.</summary>
        public void SaveAll(List<string> failed)
        {
            foreach (ViewerHoldEdit edit in _setup.Edits)
            {
                if (edit.Dirty && !TrySave(edit, edit.PrefabDirty, LibraryDirty(edit), out string error))
                {
                    failed.Add($"{edit.Name}: {error}");
                }
            }

            if (_setup.Bench.HandPoses.AnyDirty && !_setup.Bench.HandPoses.Save(out string poseError))
            {
                failed.Add($"the hold guide: {poseError}");
            }
        }

        /// <summary>The item has edits that go into the held item poses asset, not into its prefab.</summary>
        private static bool LibraryDirty(ViewerHoldEdit edit) =>
            edit.OwnGripsDirty || edit.CombatDirty || edit.HandPosesDirty || edit.DualDirty || edit.PastedAll;

        /// <summary>The edits are the viewer's own copies: nothing the game reads has them until they are saved.</summary>
        public void Close()
        {
        }

        /// <summary>How many items have edits that are not saved yet, and the hand pose when it has some.</summary>
        public int DirtyCount()
        {
            int count = _setup.Bench.HandPoses.AnyDirty ? 1 : 0;
            foreach (ViewerHoldEdit edit in _setup.Edits)
            {
                if (edit.Dirty)
                {
                    count++;
                }
            }

            return count;
        }
    }
}
