using System.Collections.Generic;
using Coimbra;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// What both bodies hold: the item for the stance (and the off hand's), copied into each body's hand, with the gun's
    /// muzzle and magazine and the melee weapon's striking end.
    /// </summary>
    public sealed class ViewerLoadout
    {
        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerLoadout(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        private bool _heldDirty = true;
        private readonly List<GameObject> _heldCopies = new();
        private bool _emptyHanded;
        private GameObject _armHoldWeapon;
        private ArmHoldPose _armHoldOfWeapon;

        /// <summary>The item picked for the stance; <see cref="Weapon"/> is what is held.</summary>
        internal GameObject ChosenItem { get; set; }

        internal bool WeaponInLeftHand { get; set; }
        internal bool OffHandBusy { get; set; }

        /// <summary>
        /// The chosen item is held in any stance, not only the one that suits its kind (the Item holds mode puts a gun in
        /// whichever stance it is tried in).
        /// </summary>
        internal bool KeepChosenItem { get; set; }

        /// <summary>The held weapon's copy in each body.</summary>
        internal GameObject ProceduralWeaponCopy { get; private set; }

        internal GameObject TwinWeaponCopy { get; private set; }
        internal Transform ProceduralMuzzle { get; private set; }
        /// <summary>The root of the procedural body's copy of the weapon prefab.</summary>
        internal Transform ProceduralItemRoot { get; private set; }
        internal Transform TwinMuzzle { get; private set; }
        internal ViewerHeldMagazine ProceduralMagazine { get; private set; }
        internal ViewerHeldMagazine TwinMagazine { get; private set; }

        /// <summary>The held melee weapon's far end on the procedural body, null for fists or no weapon.</summary>
        public Transform ProceduralStrikePoint { get; private set; }

        /// <summary>The same point on the twin's copy of the weapon.</summary>
        public Transform TwinStrikePoint { get; private set; }

        /// <summary>Melee without the held item: both bodies swing their fists.</summary>
        public bool EmptyHanded
        {
            get => _emptyHanded;
            set
            {
                _heldDirty |= _emptyHanded != value;
                _emptyHanded = value;
            }
        }

        /// <summary>The item prefab held in the current stance (null in Peaceful, and in Melee when empty-handed).</summary>
        public GameObject Weapon => _viewer.Stance == ViewerStance.Peaceful || (_viewer.Stance == ViewerStance.Melee && _emptyHanded) ? null : ChosenItem;

        /// <summary>
        /// How the arms hold the item in hand, as the game decides it from the item's traits (<see cref="HumanoidBodyStateBridge.ArmHoldFor"/>):
        /// raised ready for an item with a weapon trait, else a plain item, which in a melee stance is the unarmed guard with
        /// both fists up, and nothing in hand is the default.
        /// </summary>
        public ArmHoldPose ArmHold
        {
            get
            {
                GameObject weapon = Weapon;
                if (weapon == null)
                {
                    return ArmHoldPose.Default;
                }

                if (weapon != _armHoldWeapon)
                {
                    _armHoldWeapon = weapon;
                    _armHoldOfWeapon = HumanoidBodyStateBridge.ArmHoldFor(StartingTraits(weapon.GetComponent<Item>()));
                }

                return _armHoldOfWeapon;
            }
        }

        /// <summary>
        /// The traits an item prefab starts with: what <see cref="Item.Traits"/> holds once it spawns, which a prefab never does.
        /// Read from its serialized list in the Editor, where the viewer runs; none in a player.
        /// </summary>
        internal static List<Trait> StartingTraits(Item item)
        {
            List<Trait> traits = new();
#if UNITY_EDITOR
            UnityEditor.SerializedProperty list = item != null ? new UnityEditor.SerializedObject(item).FindProperty("_startingTraits") : null;
            for (int i = 0; list != null && i < list.arraySize; i++)
            {
                if (list.GetArrayElementAtIndex(i).objectReferenceValue is Trait trait)
                {
                    traits.Add(trait);
                }
            }
#endif
            return traits;
        }

        /// <summary>The held items are rebuilt next frame.</summary>
        internal void MarkDirty()
        {
            _heldDirty = true;
            _armHoldWeapon = null;
        }

        /// <summary>
        /// The item for the stance (the chosen one if it suits, else the first that does), copied into both bodies'
        /// gun hand, and a melee item into the other hand when a pistol is held with the off hand busy.
        /// </summary>
        internal void Update()
        {
            if (!_heldDirty)
            {
                return;
            }

            _heldDirty = false;
            foreach (GameObject copy in _heldCopies)
            {
                copy.Dispose(true);
            }

            _heldCopies.Clear();
            ProceduralWeaponCopy = null;
            TwinWeaponCopy = null;
            ProceduralMuzzle = null;
            ProceduralItemRoot = null;
            TwinMuzzle = null;
            ProceduralMagazine = default;
            TwinMagazine = default;
            ProceduralStrikePoint = null;
            TwinStrikePoint = null;
            _viewer.ItemPositioning.Clear();
            if (_viewer.Stance == ViewerStance.Peaceful || (_viewer.Stance == ViewerStance.Melee && _emptyHanded))
            {
                return;
            }

            ViewerItemKind kind = KindFor(_viewer.Stance);
            if (ChosenItem == null || (!KeepChosenItem && ViewerHeldItem.LoadoutKindOf(ChosenItem) != kind))
            {
                ChosenItem = FirstItem(kind);
            }

            if (ChosenItem != null)
            {
                Hold(ChosenItem, WeaponInLeftHand, true);
            }

            GameObject offHandItem = _viewer.Stance == ViewerStance.Pistol && OffHandBusy ? FirstItem(ViewerItemKind.Melee) : null;
            if (offHandItem != null)
            {
                Hold(offHandItem, !WeaponInLeftHand, false);
            }

            UpdateStrikePoints();
        }

        private void Hold(GameObject prefab, bool leftHand, bool isWeapon)
        {
            ProceduralRig rig = _viewer.ProceduralAnimator.Rig;
            Transform proceduralDisplay = rig != null ? (leftHand ? rig.HoldLeft : rig.HoldRight) : null;
            if (proceduralDisplay != null)
            {
                GameObject pivot = ViewerHeldItem.Attach(prefab, proceduralDisplay, leftHand, out Transform muzzle, out Transform itemRoot);
                GameObject copy = isWeapon ? _viewer.ItemPositioning.Adopt(prefab, pivot, itemRoot, leftHand) : pivot;
                _heldCopies.Add(copy);
                if (isWeapon)
                {
                    ProceduralMuzzle = muzzle;
                    ProceduralItemRoot = itemRoot;
                    ProceduralWeaponCopy = copy;
                    ProceduralMagazine = new ViewerHeldMagazine(prefab, itemRoot);
                }
            }

            Transform twinDisplay = ViewerScene.FindDeep(_viewer.Twin.Body.transform, leftHand ? HumanoidBoneNames.HoldLeft : HumanoidBoneNames.HoldRight);
            if (twinDisplay != null)
            {
                GameObject copy = ViewerHeldItem.Attach(prefab, twinDisplay, leftHand, out Transform twinMuzzle, out Transform twinItemRoot);
                _heldCopies.Add(copy);
                if (isWeapon)
                {
                    _viewer.ItemPositioning.TwinItemRoot = twinItemRoot;
                    TwinWeaponCopy = copy;
                    TwinMuzzle = twinMuzzle;
                    TwinMagazine = new ViewerHeldMagazine(prefab, twinItemRoot);
                }
            }
        }

        /// <summary>A held weapon copy that leaves the hand (a throw): the body lets go of it, and of its grips.</summary>
        internal void Release(GameObject copy, bool procedural)
        {
            // The held copy is the weapon itself: it leaves the hand and the body's grips on it go.
            _heldCopies.Remove(copy);
            if (procedural)
            {
                ProceduralMuzzle = null;
                ProceduralItemRoot = null;
                ProceduralStrikePoint = null;
                ProceduralWeaponCopy = null;
                _viewer.ItemPositioning.Clear();
            }
            else
            {
                TwinStrikePoint = null;
                TwinWeaponCopy = null;
            }
        }

        internal static ViewerItemKind KindFor(ViewerStance stance) => stance switch
        {
            ViewerStance.Rifle => ViewerItemKind.Rifle,
            ViewerStance.Pistol => ViewerItemKind.Pistol,
            _ => ViewerItemKind.Melee,
        };

        internal GameObject FirstItem(ViewerItemKind kind)
        {
            foreach (GameObject item in _viewer.HeldItems)
            {
                if (item != null && ViewerHeldItem.LoadoutKindOf(item) == kind)
                {
                    return item;
                }
            }

            return null;
        }

        /// <summary>
        /// A child at the item's far end from the hand: the end of its mesh bounds' longest axis that is further from the
        /// hand. A swing strikes with it.
        /// </summary>
        private static Transform CreateStrikePoint(Transform itemRoot, Transform hand)
        {
            if (itemRoot == null || hand == null)
            {
                return null;
            }

            bool any = false;
            Bounds bounds = default;
            foreach (MeshFilter filter in itemRoot.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null)
                {
                    continue;
                }

                Bounds mesh = filter.sharedMesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 local = new(
                        (corner & 1) == 0 ? mesh.min.x : mesh.max.x,
                        (corner & 2) == 0 ? mesh.min.y : mesh.max.y,
                        (corner & 4) == 0 ? mesh.min.z : mesh.max.z);
                    Vector3 point = itemRoot.InverseTransformPoint(filter.transform.TransformPoint(local));
                    if (!any)
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        bounds.Encapsulate(point);
                    }
                }
            }

            if (!any)
            {
                return null;
            }

            Vector3 size = bounds.size;
            int axis = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
            Vector3 handInItem = itemRoot.InverseTransformPoint(hand.position);
            Vector3 tip = bounds.center;
            tip[axis] += (handInItem[axis] > bounds.center[axis] ? -0.5f : 0.5f) * size[axis];
            Transform strikePoint = new GameObject("Striking End").transform;
            strikePoint.SetParent(itemRoot, false);
            strikePoint.localPosition = tip;
            return strikePoint;
        }

        /// <summary>After the held items change: the melee weapon's striking end on both copies.</summary>
        private void UpdateStrikePoints()
        {
            ProceduralStrikePoint = null;
            TwinStrikePoint = null;
            if (Weapon == null || ViewerHeldItem.LoadoutKindOf(Weapon) != ViewerItemKind.Melee || _viewer.ProceduralAnimator.Rig == null)
            {
                return;
            }

            ProceduralRig rig = _viewer.ProceduralAnimator.Rig;
            ProceduralStrikePoint = CreateStrikePoint(_viewer.ItemPositioning.HeldItemRoot, WeaponInLeftHand ? rig.ArmLeft.End : rig.ArmRight.End);
            TwinStrikePoint = CreateStrikePoint(_viewer.ItemPositioning.TwinItemRoot, ViewerScene.FindDeep(_viewer.Twin.Body.transform, WeaponInLeftHand ? HumanoidBoneNames.HandLeft : HumanoidBoneNames.HandRight));
        }

        /// <summary>The first rifle with a magazine (the M4's reload is the one the clip was measured on).</summary>
        internal GameObject PreferredRifle()
        {
            foreach (GameObject item in _viewer.HeldItems)
            {
                if (item != null && ViewerHeldItem.LoadoutKindOf(item) == ViewerItemKind.Rifle
                    && item.TryGetComponent(out RangedWeaponItemExtension gun) && gun.Magazine != null)
                {
                    return item;
                }
            }

            return FirstItem(ViewerItemKind.Rifle);
        }

        /// <summary>The stun baton when the viewer has it (the swings' reference weapon), else the first melee item.</summary>
        internal GameObject PreferredMeleeItem()
        {
            foreach (GameObject item in _viewer.HeldItems)
            {
                if (item != null && item.name == "StunBaton")
                {
                    return item;
                }
            }

            return FirstItem(ViewerItemKind.Melee);
        }

        internal void DrawPicker()
        {
            ViewerItemKind kind = KindFor(_viewer.Stance);
            List<GameObject> choices = new();
            foreach (GameObject item in _viewer.HeldItems)
            {
                if (item != null && ViewerHeldItem.LoadoutKindOf(item) == kind)
                {
                    choices.Add(item);
                }
            }

            if (choices.Count == 0)
            {
                GUILayout.Label($"No {kind.ToString().ToLowerInvariant()} item assigned on the viewer: posing empty-handed.", ViewerGui.SmallLabel());
            }
            else
            {
                string[] names = choices.ConvertAll(item => item.name).ToArray();
                int selected = Mathf.Max(0, choices.IndexOf(ChosenItem));
                int picked = GUILayout.SelectionGrid(selected, names, 3);
                if (choices[picked] != ChosenItem)
                {
                    ChosenItem = choices[picked];
                    _heldDirty = true;
                }
            }

            if (_viewer.Stance == ViewerStance.Melee)
            {
                EmptyHanded = GUILayout.Toggle(_emptyHanded, "Empty-handed (fists)");
            }

            GUILayout.BeginHorizontal();
            bool left = GUILayout.Toggle(WeaponInLeftHand, "In left hand");
            bool busy = OffHandBusy;
            if (_viewer.Stance == ViewerStance.Pistol)
            {
                busy = GUILayout.Toggle(OffHandBusy, "Off hand busy");
            }

            GUILayout.EndHorizontal();
            if (left != WeaponInLeftHand || busy != OffHandBusy)
            {
                WeaponInLeftHand = left;
                OffHandBusy = busy;
                _heldDirty = true;
            }
        }
    }
}
