using System.Collections.Generic;
using Coimbra;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>The held item with its carry hold laid on the rig (<see cref="ViewerActionItem.TryLayCarry"/>).</summary>
    internal struct ViewerCarriedItem
    {
        /// <summary>The item's root, world space.</summary>
        internal Vector3 Position;
        internal Quaternion Rotation;
        /// <summary>The middle of its top and its up when it stands, in the root's frame (metres, before its turn).</summary>
        internal Vector3 Top;
        internal Vector3 Up;
        /// <summary>Its lid socket, in the root's frame as <see cref="Top"/> is; null when it has none.</summary>
        internal Vector3? Lid;
        /// <summary>The bones the hold turns.</summary>
        internal List<Transform> Bones;
    }

    /// <summary>
    /// The item the Actions mode picks up or puts down (a soda can unless another is picked): on a small table or the floor at
    /// the reach's spot, or in the right hand, where the arm takes its carry hold as <see cref="HumanoidHoldPoses"/> does once the
    /// reach lets go of it.
    /// </summary>
    internal sealed class ViewerActionItem
    {
        private const string DefaultItem = "SodaCanCola";

        private const float TableThickness = 0.04f;

        private readonly ViewerWorkbench _bench;
        private readonly ProceduralAnimationViewer _viewer;

        private GameObject _prefab;
        // The copies are of this one: the table's and the hand's.
        private GameObject _built;
        private GameObject _props;
        private Transform _onTable;
        private Transform _top;
        private Transform _post;
        private GameObject _inHand;
        // From the item's origin to the middle of its mesh, and half its height, as it stands on the table.
        private Vector3 _centre;
        private float _halfHeight;
        private HoldStyle _style;
        private HoldGuide.Pose _own;
        private ArmHoldPose _armHold;
        private float _weight;
        // The hold editor's unsaved grip, when the item is the one it edits.
        private ItemGrip? _grip;

        internal ViewerActionItem(ViewerWorkbench bench)
        {
            _bench = bench;
            _viewer = bench.Viewer;
        }

        /// <summary>The item picked up or put down.</summary>
        internal GameObject Prefab
        {
            get
            {
                if (_prefab == null)
                {
                    _prefab = Default();
                }

                return _prefab;
            }

            set => _prefab = value;
        }

        /// <summary>The hand keeps the grip point the carry hold gives it while an action has the arm (the item is being used in it).</summary>
        internal bool KeepsSocket { get; set; }

        /// <summary>
        /// Lays the item's carry hold on the right arm of the rig as it is now, the hand's grip point where that hold puts it, and
        /// says where the item then is. The body poses itself again on its next frame. False without an item or a hand.
        /// </summary>
        internal bool TryLayCarry(out ViewerCarriedItem carried)
        {
            carried = default;
            GameObject prefab = Prefab;
            ViewerHoldHand hand = _bench.HandOf(false);
            if (prefab == null || hand.Socket == null || hand.Bones == null)
            {
                return false;
            }

            if (prefab != _built)
            {
                Build(prefab);
            }

            HoldGuide.Pose pose = _bench.HandPoses.PoseOf(_style);
            if (pose == null)
            {
                return false;
            }

            Transform[] presetBones = hand.BonesOf(pose);
            Transform[] ownBones = _own != null ? hand.BonesOf(_own) : null;
            HumanoidHoldPoses.LayCarry(pose, presetBones, _own, ownBones, false, 1f);
            HoldGuide.SocketPose(pose, false, 1f, hand.RestPosition, hand.RestRotation, out Vector3 position, out Quaternion rotation);
            hand.Socket.SetLocalPositionAndRotation(position, rotation);

            ItemGrip grip;
            if (_grip.HasValue)
            {
                grip = _grip.Value;
            }
            else
            {
                ViewerHeldItem.GripFor(prefab, false, out Vector3 gripPosition, out Quaternion gripRotation);
                grip = new ItemGrip(gripPosition, gripRotation);
            }

            grip.ItemInSocket(prefab.transform.localScale, out Vector3 local, out Quaternion localRotation);
            ViewerHoldMath.Carry(hand.Socket.position, hand.Socket.rotation, Vector3.Scale(hand.Socket.lossyScale, local), localRotation,
                out carried.Position, out carried.Rotation);
            Quaternion upright = Quaternion.Inverse(prefab.transform.localRotation);
            carried.Up = upright * Vector3.up;
            carried.Top = upright * (_centre + (Vector3.up * _halfHeight));
            Transform lid = prefab.transform.Find(ViewerItemClips.LidSocket);
            carried.Lid = lid != null ? Vector3.Scale(prefab.transform.localScale, lid.localPosition) : null;
            carried.Bones = new List<Transform>();
            foreach (Transform[] bones in new[] { presetBones, ownBones })
            {
                foreach (Transform bone in bones ?? System.Array.Empty<Transform>())
                {
                    if (bone != null && !carried.Bones.Contains(bone))
                    {
                        carried.Bones.Add(bone);
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Every frame of an action that moves it: the item at <paramref name="spot"/> (world space; <paramref name="onTable"/> on a
        /// table's top there, else on the floor), or in the hand. <paramref name="carried"/>: it was in the hand before the action,
        /// so the arm holds it already.
        /// </summary>
        internal void Show(Vector3 spot, bool held, bool onTable, bool carried)
        {
            GameObject prefab = Prefab;
            if (prefab == null)
            {
                return;
            }

            if (prefab != _built)
            {
                Build(prefab);
            }

            Vector3 centre = onTable ? spot : new Vector3(spot.x, _halfHeight, spot.z);
            float top = spot.y - _halfHeight;
            _onTable.position = centre - _centre;
            _top.position = new Vector3(spot.x, top - (TableThickness * 0.5f), spot.z);
            float leg = Mathf.Max(0.01f, top - TableThickness);
            _post.position = new Vector3(spot.x, leg * 0.5f, spot.z);
            _post.localScale = new Vector3(0.06f, leg, 0.06f);
            _top.gameObject.SetActive(onTable);
            _post.gameObject.SetActive(onTable);
            _onTable.gameObject.SetActive(!held);
            if (held && carried)
            {
                _weight = 1f;
            }

            Transform socket = _bench.HandOf(false).Socket;
            if (held && _inHand == null && socket != null)
            {
                _inHand = ViewerHeldItem.Attach(prefab, socket, false, _grip, out _, out _);
            }
            else if (!held && _inHand != null)
            {
                _inHand.Dispose(true);
                _inHand = null;
            }
        }

        /// <summary>Where the lid socket of the item in hand is now, world space; false without one.</summary>
        internal bool TryGetLid(out Vector3 point)
        {
            if (_inHand != null)
            {
                foreach (Transform child in _inHand.GetComponentsInChildren<Transform>(true))
                {
                    if (child.name == ViewerItemClips.LidSocket)
                    {
                        point = child.position;
                        return true;
                    }
                }
            }

            point = default;
            return false;
        }

        /// <summary>Takes the table and the item away, and gives the hand its socket back.</summary>
        internal void Clear()
        {
            if (_props != null)
            {
                _props.Dispose(true);
                _props = null;
            }

            if (_inHand != null)
            {
                _inHand.Dispose(true);
                _inHand = null;
            }

            if (_weight > 0f)
            {
                _weight = 0f;
                _bench.HandOf(false).Rest();
            }

            _built = null;
        }

        /// <summary>The arm hold the game sets while the item is in the hand.</summary>
        internal void Drive(ref ProceduralCombatState state)
        {
            if (_inHand != null)
            {
                state.ArmHold = _armHold;
            }
        }

        /// <summary>
        /// After the procedural body has posed (the order the game's <see cref="HumanoidHoldPoses"/> runs): the arm eases into the
        /// carry hold, as far as neither the reach nor a combat stance has it.
        /// </summary>
        internal void Pose()
        {
            ProceduralHumanoidAnimator body = _viewer.ProceduralAnimator;
            ViewerHoldHand hand = _bench.HandOf(false);
            if (body == null || _built == null || hand.Socket == null || hand.Bones == null)
            {
                return;
            }

            _weight = Mathf.MoveTowards(_weight, _inHand != null ? 1f : 0f, Time.deltaTime / HoldAnimation.BlendSeconds);
            float shown = _weight * (1f - body.ArmTaken(false)) * (1f - body.CombatBlend);
            float socketShown = KeepsSocket ? _weight : shown;
            HoldGuide.Pose pose = socketShown > 0f ? _bench.HandPoses.PoseOf(_style) : null;
            if (pose != null && shown > 0f)
            {
                HumanoidHoldPoses.LayCarry(pose, hand.BonesOf(pose), _own, _own != null ? hand.BonesOf(_own) : null, false, shown);
            }

            HoldGuide.SocketPose(pose, false, socketShown, hand.RestPosition, hand.RestRotation, out Vector3 position, out Quaternion rotation);
            hand.Socket.SetLocalPositionAndRotation(position, rotation);
            if (pose != null)
            {
                body.RecordPose();
            }
        }

        private void Build(GameObject prefab)
        {
            Clear();
            _built = prefab;
            Item item = prefab.GetComponent<Item>();
            ViewerItemCatalog.Entry entry = _bench.Catalog.Find(prefab);
            // The item the hold editor has open shows as it is edited there, saved or not.
            ViewerHoldEdit edit = _bench.Holds.Edit != null && _bench.Holds.Edit.Prefab == prefab ? _bench.Holds.Edit : null;
            _style = edit != null ? edit.ResolvedStyle : entry != null ? entry.Style : HoldStyles.Resolve(item);
            HoldGuide.Pose edited = edit?.HandPoseOf(HeldItemSituation.Carry, false);
            _own = edit == null ? HumanoidHoldPoses.FindOwnCarry(_viewer.HeldItemPoses, prefab.name)
                : edited != null && edited.Bones.Length > 0 ? edited : null;
            _grip = edit?.GripOf(false);
            _armHold = HumanoidBodyStateBridge.ArmHoldFor(ViewerLoadout.StartingTraits(item));

            _props = new GameObject("Action item and table");
            _props.transform.SetParent(_viewer.transform, false);
            _top = Block("Table top", new Vector3(0.4f, TableThickness, 0.3f));
            _post = Block("Table post", new Vector3(0.06f, 0.8f, 0.06f));
            _onTable = ViewerHeldItem.CopyVisual(prefab.transform, _props.transform);
            _onTable.localPosition = Vector3.zero;

            Renderer[] renderers = _onTable.GetComponentsInChildren<Renderer>();
            Bounds bounds = new(_onTable.position, Vector3.zero);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (i == 0)
                {
                    bounds = renderers[i].bounds;
                }
                else
                {
                    bounds.Encapsulate(renderers[i].bounds);
                }
            }

            _centre = bounds.center - _onTable.position;
            _halfHeight = bounds.extents.y;
        }

        private Transform Block(string blockName, Vector3 size)
        {
            GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = blockName;
            Object.DestroyImmediate(block.GetComponent<Collider>());
            block.transform.SetParent(_props.transform, false);
            block.transform.localScale = size;
            ViewerScene.SetColor(block.GetComponent<Renderer>(), new Color(0.36f, 0.34f, 0.32f));
            return block.transform;
        }

        private GameObject Default()
        {
            GameObject can = null;
            foreach (ViewerItemCatalog.Entry entry in _bench.Catalog.All)
            {
                if (entry.Name == DefaultItem)
                {
                    return entry.Prefab;
                }

                if (can == null && entry.Name.StartsWith("SodaCan", System.StringComparison.Ordinal))
                {
                    can = entry.Prefab;
                }
            }

            return can != null || _bench.Catalog.All.Count == 0 ? can : _bench.Catalog.All[0].Prefab;
        }
    }
}
