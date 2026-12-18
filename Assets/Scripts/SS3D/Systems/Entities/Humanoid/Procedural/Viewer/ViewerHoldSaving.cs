using SS3D.Systems.Entities.Humanoid.Body;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// Saving in the Item holds mode. An item's grips and hold style go into its prefab; its throw, point and dual-wield
    /// grips and its own hand poses go into the viewer's working copy of the held item poses, and that item's entries from
    /// there into the asset (its combat grips are the copy's own, already changed). A hold style's preset goes into the hold
    /// guide file. Ctrl+S and the panel's SAVE save what the open tab edits; SAVE ALL saves everything unsaved.
    /// </summary>
    internal sealed class ViewerHoldSaving
    {
        private readonly ViewerHoldSetup _setup;
        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerHoldSaving(ViewerHoldSetup setup)
        {
            _setup = setup;
            _viewer = setup.Viewer;
        }

        /// <summary>Something the open tab edits is unsaved (the panel's SAVE lights up).</summary>
        internal bool CurrentDirty => _setup.Target.Tab switch
        {
            ViewerHoldTab.Grip => GripTabDirty,
            ViewerHoldTab.Objects => _setup.Seats.CurrentDirty,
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
            if (target.Tab == ViewerHoldTab.Objects)
            {
                _setup.Seats.SaveCurrent();
            }
            else if (target.Tab != ViewerHoldTab.Pose || _setup.Edit is { PastedAll: true })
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
#if UNITY_EDITOR
            bool prefab = edit.PrefabDirty;
            bool library = edit.ThrowDirty || edit.ThrowUnderDirty || edit.PointDirty || edit.CombatDirty || edit.HandPosesDirty || edit.DualDirty || edit.PastedAll;
            if (!prefab && !library)
            {
                _setup.Say($"{edit.Name} has nothing unsaved.", ViewerStatusKind.Info);
                return true;
            }

            if (library && !SaveLibrary(edit, out string libraryError))
            {
                _setup.Say($"Not saved: {libraryError}", ViewerStatusKind.Error);
                return false;
            }

            if (prefab)
            {
                ViewerHoldCatalog.Entry entry = _setup.Catalog.Find(edit.Prefab);
                string path = entry != null ? entry.Path : UnityEditor.AssetDatabase.GetAssetPath(edit.Prefab);
                if (!ViewerHoldPrefabs.Save(path, edit, out string error))
                {
                    _setup.Say($"Not saved: {error}", ViewerStatusKind.Error);
                    return false;
                }
            }

            edit.Reload();
            edit.RememberAllCombat();
            if (edit == _setup.Edit)
            {
                _setup.RefreshStyle();
            }

            _setup.Say(prefab
                ? $"Saved {edit.Name}. FishNet may also have rewritten its PrefabId: commit that too."
                : $"Saved {edit.Name}'s grips into the held item poses asset.", ViewerStatusKind.Ok);
            return true;
#else
            _setup.Say("Saving needs the Editor.", ViewerStatusKind.Error);
            return false;
#endif
        }

#if UNITY_EDITOR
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

            if (edit.ThrowDirty)
            {
                if (edit.HasThrow)
                {
                    ItemGrip grip = edit.ThrowGrip;
                    library.SetThrowGrip(edit.Prefab, new HandGrip { Position = grip.Position, Rotation = grip.Rotation.eulerAngles });
                }
                else
                {
                    library.RemoveThrowGrip(edit.Prefab);
                }
            }

            if (edit.ThrowUnderDirty)
            {
                if (edit.HasThrowUnder)
                {
                    ItemGrip grip = edit.ThrowUnderGrip;
                    library.SetThrowUnderGrip(edit.Prefab, new HandGrip { Position = grip.Position, Rotation = grip.Rotation.eulerAngles });
                }
                else
                {
                    library.RemoveThrowUnderGrip(edit.Prefab);
                }
            }

            if (edit.PointDirty)
            {
                if (edit.HasPoint)
                {
                    ItemGrip grip = edit.PointGrip;
                    library.SetPointGrip(edit.Prefab, new HandGrip { Position = grip.Position, Rotation = grip.Rotation.eulerAngles });
                }
                else
                {
                    library.RemovePointGrip(edit.Prefab);
                }
            }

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
#endif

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
            if (!_setup.HandPose.Save(out string error))
            {
                _setup.Say($"Not saved: {error}", ViewerStatusKind.Error);
                return false;
            }

            _setup.Say("Saved the preset in the hold guide. Every item held that way that sets no pose of its own has it.", ViewerStatusKind.Ok);
            return true;
        }

        /// <summary>Saves every item with unsaved edits, and the hand pose when it has some.</summary>
        internal void SaveAll()
        {
            if (!_setup.Seats.SaveAll())
            {
                return;
            }

            int saved = 0;
            foreach (ViewerHoldEdit edit in _setup.Edits)
            {
                if (edit.Dirty)
                {
                    if (!Save(edit))
                    {
                        return;
                    }

                    saved++;
                }
            }

            if (_setup.HandPose.AnyDirty)
            {
                if (!SavePose())
                {
                    return;
                }

                saved++;
            }

            _setup.Say($"Saved {saved} {(saved == 1 ? "change" : "changes")}.", ViewerStatusKind.Ok);
        }

        /// <summary>How many items have edits that are not saved yet, and the hand pose when it has some.</summary>
        internal int DirtyCount()
        {
            int count = (_setup.HandPose.AnyDirty ? 1 : 0) + _setup.Seats.DirtyCount();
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
