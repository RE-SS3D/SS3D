using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The held item poses the viewer works on: a copy of <c>HeldItemPoses.asset</c> made when the viewer starts, which the bodies
    /// read and every mode edits live, and the asset itself, which changes only when something is saved, and then only by what was
    /// saved. The viewer used to edit the asset in place, so what nobody saved still reached the disk: saving one item wrote every
    /// item's pending combat grips, showing an item added entries to the asset, and Play mode left the asset changed for the
    /// Editor's next save.
    /// </summary>
    public sealed class ViewerPoseStore
    {
        private readonly HashSet<GameObject> _captured = new();

        public ViewerPoseStore(HeldItemPoseLibrary asset)
        {
            Asset = asset;
            if (asset == null)
            {
                return;
            }

            Working = Object.Instantiate(asset);
            // The same name as the asset, so copying the whole of it back keeps the asset's name.
            Working.name = asset.name;
            Working.hideFlags = HideFlags.DontSave;
        }

        /// <summary>The asset on disk (the game's), or null when the viewer has none.</summary>
        public HeldItemPoseLibrary Asset { get; }

        /// <summary>The copy the viewer's bodies read and its modes edit, or null when the viewer has no asset.</summary>
        public HeldItemPoseLibrary Working { get; }

        /// <summary>How many items' grips were captured again and are not in the asset yet.</summary>
        internal int CapturedCount => _captured.Count;

        /// <summary>The items whose grips were captured again and are not in the asset yet.</summary>
        internal List<GameObject> Captured() => new(_captured);

        /// <summary>The working copy has a new capture of the item's grip: unsaved until the item is written, whoever writes it.</summary>
        internal void MarkCaptured(GameObject item) => _captured.Add(item);

        /// <summary>The captures are not to be saved any more (the viewer is going).</summary>
        internal void ForgetCaptures() => _captured.Clear();

        /// <summary>Writes everything the working copy has for one item into the asset (every hold and hand pose of it), and saves the asset.</summary>
        public bool SaveItem(GameObject item, out string error)
        {
            if (!CanSave(out error))
            {
                return false;
            }

            if (item == null)
            {
                error = "there is no item to save";
                return false;
            }

            CopyItem(Working, Asset, item);
            Write();
            _captured.Remove(item);
            return true;
        }

        /// <summary>Writes one hand pose of one item into the asset, and saves the asset; the item's other edits stay unsaved.</summary>
        public bool SaveHandPose(GameObject item, HeldItemSituation situation, bool secondary, out string error)
        {
            if (!CanSave(out error))
            {
                return false;
            }

            if (item == null)
            {
                error = "there is no item to save";
                return false;
            }

            CopyHandPose(Working, Asset, item, situation, secondary);
            Write();
            return true;
        }

        /// <summary>Writes the whole working copy into the asset (a capture of every item's grip), and saves the asset.</summary>
        public bool SaveAll(out string error)
        {
            if (!CanSave(out error))
            {
                return false;
            }

            // The copy carries the working copy's object settings too: the asset keeps its own (DontSave would stop it saving).
            HideFlags flags = Asset.hideFlags;
            string name = Asset.name;
            UnityEditor.EditorUtility.CopySerialized(Working, Asset);
            Asset.hideFlags = flags;
            Asset.name = name;
            Write();
            _captured.Clear();
            return true;
        }

        /// <summary>Destroys the working copy (the viewer is going).</summary>
        public void Dispose()
        {
            if (Working == null)
            {
                return;
            }

            if (UnityEngine.Application.isPlaying)
            {
                Object.Destroy(Working);
            }
            else
            {
                Object.DestroyImmediate(Working);
            }
        }

        /// <summary>
        /// Makes <paramref name="to"/> hold for <paramref name="item"/> what <paramref name="from"/> holds for it: the aim and
        /// one-handed grips, the throw, underhand and point grips, the two-guns setting and every hand pose (copied, so later edits
        /// of one do not reach the other). Other items are not touched. An aim entry <paramref name="from"/> lacks is kept, as the
        /// library has no way to drop one.
        /// </summary>
        public static void CopyItem(HeldItemPoseLibrary from, HeldItemPoseLibrary to, GameObject item)
        {
            if (from == null || to == null || item == null)
            {
                return;
            }

            if (from.TryGet(item, out HeldItemPose aim))
            {
                if (to.TryGet(item, out HeldItemPose target))
                {
                    CopyPose(aim, target);
                }
                else
                {
                    to.Add(ClonePose(aim));
                }
            }

            if (from.TryGetOneHanded(item, out HeldItemPose oneHanded))
            {
                if (to.TryGetOneHanded(item, out HeldItemPose target))
                {
                    CopyPose(oneHanded, target);
                }
                else
                {
                    to.AddOneHanded(ClonePose(oneHanded));
                }
            }
            else
            {
                to.RemoveOneHanded(item);
            }

            foreach (ViewerHoldContext hold in ViewerOwnGrips.Holds)
            {
                HeldItemSituation situation = ViewerOwnGrips.SituationOf(hold);
                if (from.TryGetGrip(item, situation, out HandGrip grip))
                {
                    to.SetGrip(item, situation, grip);
                }
                else
                {
                    to.RemoveGrip(item, situation);
                }
            }

            if (from.TryGetDualWield(item, out HeldItemDualWield dual))
            {
                to.SetDualWield(item, dual.Custom, dual.Offset);
            }
            else
            {
                to.RemoveDualWield(item);
            }

            foreach (HeldItemSituation situation in (HeldItemSituation[])Enum.GetValues(typeof(HeldItemSituation)))
            {
                CopyHandPose(from, to, item, situation, false);
                CopyHandPose(from, to, item, situation, true);
            }
        }

        /// <summary>Makes <paramref name="to"/>'s hand pose of the item in a situation what <paramref name="from"/>'s is (or none).</summary>
        public static void CopyHandPose(HeldItemPoseLibrary from, HeldItemPoseLibrary to, GameObject item, HeldItemSituation situation, bool secondary)
        {
            if (from == null || to == null || item == null)
            {
                return;
            }

            HeldItemHandPose pose = from.GetHandPose(item, situation, secondary);
            if (pose != null && pose.Bones != null && pose.Bones.Length > 0)
            {
                to.SetHandPose(item, situation, secondary, pose.AsPose());
            }
            else
            {
                to.RemoveHandPose(item, situation, secondary);
            }
        }

        /// <summary>The item's combat grips, the two-handed aim's and the one-handed aim's, each a copy; null where it has none.</summary>
        internal static HeldItemPose[] Entries(HeldItemPoseLibrary library, GameObject item)
        {
            HeldItemPose[] entries = new HeldItemPose[2];
            if (library != null)
            {
                entries[0] = library.TryGet(item, out HeldItemPose aim) ? ClonePose(aim) : null;
                entries[1] = library.TryGetOneHanded(item, out HeldItemPose oneHanded) ? ClonePose(oneHanded) : null;
            }

            return entries;
        }

        /// <summary>Makes the item's combat grips <paramref name="entries"/>, into the entries it has (the body reads them live).</summary>
        internal static void WriteEntries(HeldItemPoseLibrary library, GameObject item, HeldItemPose[] entries)
        {
            if (library == null || entries == null)
            {
                return;
            }

            if (entries[0] == null)
            {
                library.Remove(item);
            }
            else
            {
                if (!library.TryGet(item, out HeldItemPose aim))
                {
                    aim = library.Add(new HeldItemPose { Item = item });
                }

                CopyPose(entries[0], aim);
            }

            if (entries[1] == null)
            {
                library.RemoveOneHanded(item);
            }
            else
            {
                if (!library.TryGetOneHanded(item, out HeldItemPose oneHanded))
                {
                    oneHanded = library.AddOneHanded(new HeldItemPose { Item = item });
                }

                CopyPose(entries[1], oneHanded);
            }
        }

        private static HeldItemPose ClonePose(HeldItemPose pose)
        {
            HeldItemPose copy = new() { Item = pose.Item };
            CopyPose(pose, copy);
            return copy;
        }

        private static void CopyPose(HeldItemPose from, HeldItemPose to)
        {
            to.Anchor = from.Anchor;
            to.ItemPlacement = from.ItemPlacement;
            to.Primary = from.Primary;
            to.PrimaryFingers = CloneShape(from.PrimaryFingers);
            to.HasSecondary = from.HasSecondary;
            to.Secondary = from.Secondary;
            to.SecondaryFingers = CloneShape(from.SecondaryFingers);
            to.CapturedFromAnimation = from.CapturedFromAnimation;
            to.PrimaryFingerBase = from.PrimaryFingerBase != null ? (Quaternion[])from.PrimaryFingerBase.Clone() : new Quaternion[0];
            to.SecondaryFingerBase = from.SecondaryFingerBase != null ? (Quaternion[])from.SecondaryFingerBase.Clone() : new Quaternion[0];
        }

        private static HandShape CloneShape(HandShape shape)
        {
            return shape == null ? new HandShape() : new HandShape { Thumb = shape.Thumb, Index = shape.Index, Middle = shape.Middle, Ring = shape.Ring };
        }

        private bool CanSave(out string error)
        {
            error = Asset == null || Working == null ? "the viewer has no held item poses asset" : null;
            return error == null;
        }

        private void Write()
        {
            UnityEditor.EditorUtility.SetDirty(Asset);
            UnityEditor.AssetDatabase.SaveAssetIfDirty(Asset);
        }
    }
}
