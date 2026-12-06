using System;
using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Tile.MapEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>The right-hand panel: the chosen item, its grip and hold on one tab and the hand pose of the same hold on the other.</summary>
    internal sealed partial class ViewerHoldView
    {
        private static readonly HoldStyle[] Styles =
        {
            HoldStyle.Auto, HoldStyle.None, HoldStyle.Briefcase, HoldStyle.Soda, HoldStyle.Platter, HoldStyle.Underarm,
            HoldStyle.HugeUnderarm, HoldStyle.ShoulderCarry, HoldStyle.Candle, HoldStyle.Pinch, HoldStyle.BriefcaseFrontHeavy,
            HoldStyle.BriefcaseBackHeavy,
        };

        private static readonly string[] StyleNames =
        {
            "AUTO", "NONE", "BRIEFCASE", "SODA", "PLATTER", "UNDERARM", "HUGE UNDER", "SHOULDER", "CANDLE", "PINCH", "BRIEF FRONT",
            "BRIEF BACK",
        };

        private VisualElement _gripBody;
        private VisualElement _poseBody;

        private void BuildEditor(VisualElement root)
        {
            VisualElement plate = El(root, "ih-plate", "ih-editor");
            BuildHeader(plate);
            BuildModeBanner(plate);
            BuildDual(plate);
            VisualElement tabs = El(plate, "ih-tabs");
            Tab(tabs, "ITEM GRIP", ViewerHoldTab.Grip, () => _setup.Edit != null && _setup.Edit.GripsDirty, "ih-hue-grip");
            Tab(tabs, "HAND POSE", ViewerHoldTab.Pose, () => _setup.HandPose.AnyDirty || (_setup.Edit != null && _setup.Edit.HandPosesDirty), "ih-hue-pose");
            BuildClipboard(plate);

            ScrollView scroll = new(ScrollViewMode.Vertical);
            scroll.AddToClassList("ih-scroll");
            plate.Add(scroll);
            _gripBody = El(scroll.contentContainer, "ih-body");
            _poseBody = El(scroll.contentContainer, "ih-body");
            BuildGrip(_gripBody);
            BuildPose(_poseBody);
            _refreshers.Add(() =>
            {
                SetShown(_gripBody, _setup.Tab == ViewerHoldTab.Grip);
                SetShown(_poseBody, _setup.Tab == ViewerHoldTab.Pose);
                scroll.EnableInClassList("is-locked", !_setup.Editing);
            });

            BuildActions(plate);
        }

        private static void SetShown(VisualElement element, bool shown)
        {
            DisplayStyle wanted = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (element.style.display != wanted)
            {
                element.style.display = wanted;
            }
        }

        private void BuildHeader(VisualElement plate)
        {
            VisualElement head = El(plate, "ih-title-row");
            Label name = Txt(head, string.Empty, "ih-name");
            VisualElement chips = El(plate, "ih-tags");
            Label category = Txt(chips, string.Empty, "ih-tag", "ih-tint-text", "ih-tint-line");
            Label hold = Txt(chips, string.Empty, "ih-tag", "ih-tag--hold");
            Label unsaved = Txt(chips, "UNSAVED", "ih-tag", "ih-tag--warn");
            string lastCategory = null;
            _refreshers.Add(() =>
            {
                ViewerHoldEdit edit = _setup.Edit;
                string title = edit != null ? edit.Name : "NO ITEM";
                if (name.text != title)
                {
                    name.text = title;
                }

                ViewerHoldCatalog.Entry entry = edit != null ? _setup.Catalog.Find(edit.Prefab) : null;
                string categoryClass = entry != null ? CategoryClass(entry.Category) : null;
                if (categoryClass != lastCategory)
                {
                    if (lastCategory != null)
                    {
                        category.RemoveFromClassList(lastCategory);
                    }

                    if (categoryClass != null)
                    {
                        category.AddToClassList(categoryClass);
                    }

                    lastCategory = categoryClass;
                }

                string categoryText = entry != null ? ViewerHoldCatalog.LabelOf(entry.Category).ToUpperInvariant() : string.Empty;
                if (category.text != categoryText)
                {
                    category.text = categoryText;
                }

                string holdText = "HOLD " + HoldName(_setup.Style);
                if (hold.text != holdText)
                {
                    hold.text = holdText;
                }

                // This item's own edits; SAVE ALL counts every item and the hand pose.
                unsaved.EnableInClassList("is-hidden", edit == null || !edit.Dirty);
            });
        }

        /// <summary>Says why the editing is off: the arm points, the saved hold shows, or the grip is for the other hand.</summary>
        private void BuildModeBanner(VisualElement plate)
        {
            Label banner = Txt(plate, string.Empty, "ih-note", "ih-note--warn", "ih-banner");
            _refreshers.Add(() =>
            {
                string text = _setup.EditBlock;
                SetShown(banner, text != null);
                if (text != null && banner.text != text)
                {
                    banner.text = text;
                }
            });
        }

        /// <summary>COPY and PASTE for what the open tab edits, and what is on the clipboard.</summary>
        private void BuildClipboard(VisualElement plate)
        {
            VisualElement clip = El(plate, "ih-clip");
            Label copy = Btn(clip, "COPY", () => _setup.Copy(), "ih-btn--small", "ih-hue-copy");
            Label paste = Btn(clip, "PASTE", () => _setup.Paste(), "ih-btn--small", "ih-hue-paste");
            Label text = Txt(clip, string.Empty, "ih-clip__text");
            _refreshers.Add(() =>
            {
                copy.EnableInClassList("is-off", !_setup.CanCopy);
                paste.EnableInClassList("is-off", !_setup.CanPaste);
                string label = _setup.ClipLabel;
                string wanted = label == null ? "CTRL+C COPY  ·  CTRL+V PASTE" : _setup.PasteBlock ?? label;
                if (text.text != wanted)
                {
                    text.text = wanted;
                }

                // A clipboard that cannot be pasted here says why, in the warning colour; a pasteable one names what it holds.
                text.EnableInClassList("is-warn", label != null && _setup.PasteBlock != null);
                text.EnableInClassList("is-held", label != null && _setup.PasteBlock == null);
            });
        }

        private void Tab(VisualElement tabs, string label, ViewerHoldTab tab, Func<bool> dirty, string hue)
        {
            VisualElement item = El(tabs, "ih-tab", hue);
            Txt(item, label, "ih-tab__label");
            VisualElement dot = El(item, "ih-tab__dirty");
            item.AddManipulator(new Clickable(() => _setup.Tab = tab));
            _refreshers.Add(() =>
            {
                item.EnableInClassList("is-on", _setup.Tab == tab);
                dot.EnableInClassList("is-on", dirty());
            });
        }

        // The item's grip and hold -------------------------------------------------------------------------------------------

        private void BuildGrip(VisualElement body)
        {
            // Which hold this tab edits: it follows what the body is doing (carrying, a throw, a combat stance).
            VisualElement which = El(body, "ih-which", "ih-hued");
            Label whichName = Txt(which, string.Empty, "ih-which__name");
            Label whichText = Txt(which, string.Empty, "ih-which__text");
            _refreshers.Add(() =>
            {
                (string name, string text, string tint) = ContextText(_setup.Context);
                if (whichName.text != name)
                {
                    whichName.text = name;
                    whichText.text = text;
                    foreach (string hue in ContextHues)
                    {
                        which.EnableInClassList(HuePrefix + hue, hue == tint);
                    }
                }
            });

            VisualElement carryOnly = El(body, "ih-carry-only");
            _refreshers.Add(() => SetShown(carryOnly, _setup.Context == ViewerHoldContext.Carry));
            Txt(carryOnly, "HOLD", "ih-cap");
            VisualElement styles = El(carryOnly, "ih-chips", "ih-chips--holds");
            for (int i = 0; i < Styles.Length; i++)
            {
                HoldStyle style = Styles[i];
                Label chip = Btn(styles, StyleNames[i], () => _setup.SetStyle(style), "ih-pick");
                _refreshers.Add(() => chip.EnableInClassList("is-on", _setup.Edit != null && _setup.Edit.OwnStyle == style));
            }

            Label held = Txt(carryOnly, string.Empty, "ih-note");
            _refreshers.Add(() =>
            {
                ViewerHoldEdit edit = _setup.Edit;
                if (edit == null)
                {
                    held.text = string.Empty;
                    return;
                }

                string source = edit.OwnStyle == HoldStyle.Auto ? $"AUTO: {HoldName(edit.AutoStyle)} BY NAME OR SIZE" : "SET ON THE ITEM";
                bool noPose = _setup.HandPose.PoseOf(_setup.Style) == null;
                string text = $"{HoldName(_setup.Style)} · {source}" + (noPose ? " · NO ARM POSE: ARM LEFT TO THE ANIMATION" : string.Empty);
                if (held.text != text)
                {
                    held.text = text;
                }
            });

            // What the gizmo moves in the carry hold: the item with its hand (the arm follows), or the item in the hand.
            VisualElement moveHead = El(carryOnly, "ih-row-head");
            Txt(moveHead, "EDIT", "ih-cap");
            Spacer(moveHead);
            Segmented(moveHead, CarryTargets, () => (int)_setup.CarryTarget, index => _setup.CarryTarget = (ViewerCarryTarget)index, null, "ih-seg--small");
            Label moveNote = Txt(carryOnly, string.Empty, "ih-note");
            _refreshers.Add(() =>
            {
                string text;
                if (_setup.MovesHand)
                {
                    text = $"MOVES THE ITEM AND ITS HAND TOGETHER: THE ARM FOLLOWS · THIS ITEM'S OWN ARM, OVER THE {HoldName(_setup.Style)} PRESET";
                }
                else
                {
                    text = "SLIDES THE ITEM IN THE HAND, WHICH STAYS · THIS ITEM'S OWN GRIP";
                }

                if (moveNote.text != text)
                {
                    moveNote.text = text;
                }
            });

            BuildCombatHold(body);

            VisualElement gripHead = El(body, "ih-row-head");
            Label gripTitle = Txt(gripHead, "GRIP", "ih-cap");
            Spacer(gripHead);
            VisualElement handSwitch = Segmented(gripHead, new[] { "RIGHT", "LEFT" }, () => _setup.EditLeft ? 1 : 0, index => _setup.EditLeft = index == 1,
                new[] { "ih-seg__item--right", "ih-seg__item--left" }, "ih-seg--small");
            // A combat hold picks what it edits (the weapon or a hand) in its own row, in terms of the weapon, not of left and right.
            _refreshers.Add(() => SetShown(handSwitch, _setup.Context != ViewerHoldContext.Combat));
            _refreshers.Add(() =>
            {
                string hand = _setup.EditLeft ? "LEFT HAND" : "RIGHT HAND";
                string text = _setup.Context switch
                {
                    ViewerHoldContext.Throw => $"THROW ABOVE · {hand}",
                    ViewerHoldContext.ThrowUnder => $"THROW BELOW · {hand}",
                    ViewerHoldContext.Point => $"POINT GRIP · {hand}",
                    ViewerHoldContext.Combat when _setup.EditsSpread => "TWO GUNS · HAND SPREAD",
                    ViewerHoldContext.Combat => _setup.CombatTarget switch
                    {
                        ViewerCombatTarget.Weapon => _setup.MovesWeaponHand ? "WEAPON + HAND · TRIGGER HAND" : $"WEAPON PLACE · ON THE {AnchorName(_setup.CombatAnchor)}",
                        ViewerCombatTarget.OtherHand => "COMBAT GRIP · OTHER HAND",
                        _ => _setup.OneHandedHold ? "ONE-HANDED GRIP · TRIGGER HAND" : _setup.IsGun ? "TWO-HANDED GRIP · TRIGGER HAND" : "COMBAT GRIP · TRIGGER HAND",
                    },
                    _ => _setup.MovesHand ? $"ITEM + HAND · {hand}" : $"GRIP · {hand}",
                };
                if (gripTitle.text != text)
                {
                    gripTitle.text = text;
                }
            });

            VisualElement shared = El(body, "ih-share");
            Label sharedText = Txt(shared, string.Empty, "ih-note", "ih-share__text");
            Label sharedButton = Btn(shared, string.Empty, () =>
            {
                ViewerHoldEdit edit = _setup.Edit;
                if (edit == null)
                {
                    return;
                }

                switch (_setup.Context)
                {
                    case ViewerHoldContext.Throw:
                        _setup.ClearThrowGrip();
                        break;
                    case ViewerHoldContext.ThrowUnder:
                        _setup.ClearThrowUnderGrip();
                        break;
                    case ViewerHoldContext.Point:
                        _setup.ClearPointGrip();
                        break;
                    case ViewerHoldContext.Carry when edit.LeftOwn:
                        _setup.JoinLeft();
                        break;
                    case ViewerHoldContext.Carry:
                        _setup.SplitLeft();
                        break;
                }
            }, "ih-btn--small");
            _refreshers.Add(() =>
            {
                ViewerHoldEdit edit = _setup.Edit;
                bool own = edit != null && edit.LeftOwn;
                string text;
                string button;
                switch (_setup.Context)
                {
                    case ViewerHoldContext.Throw:
                        bool has = edit != null && edit.HasThrow;
                        text = has ? "OWN THROW GRIP, LEFT MIRRORED" : "NO THROW GRIP: THE CARRY GRIP IS USED UNTIL YOU MOVE IT";
                        button = has ? "USE CARRY" : string.Empty;
                        break;
                    case ViewerHoldContext.ThrowUnder:
                        bool hasUnder = edit != null && edit.HasThrowUnder;
                        text = hasUnder ? "OWN GRIP FROM BELOW, LEFT MIRRORED"
                            : edit != null && edit.HasThrow ? "NO GRIP OF ITS OWN: THE THROW GRIP FROM ABOVE IS USED UNTIL YOU MOVE IT"
                            : "NO GRIP OF ITS OWN: THE CARRY GRIP IS USED UNTIL YOU MOVE IT";
                        button = hasUnder ? "USE ABOVE" : string.Empty;
                        break;
                    case ViewerHoldContext.Point:
                        bool hasPoint = edit != null && edit.HasPoint;
                        text = hasPoint ? "OWN POINT GRIP, LEFT MIRRORED" : "NO POINT GRIP: THE CARRY GRIP IS USED UNTIL YOU MOVE IT";
                        button = hasPoint ? "USE CARRY" : string.Empty;
                        break;
                    case ViewerHoldContext.Combat when _setup.EditsSpread:
                        text = "DRAG TO MOVE BOTH HANDS: OUT, DOWN OR AHEAD · THE NUMBERS ARE IN THE TWO GUNS SECTION";
                        button = string.Empty;
                        break;
                    case ViewerHoldContext.Combat:
                        text = _setup.CombatTarget switch
                        {
                            ViewerCombatTarget.Weapon => _setup.MovesWeaponHand
                                ? "THE WEAPON MOVES WITH ITS HAND · THE ARM TURNS ARE THIS ITEM'S AIM HAND POSE"
                                : "WHERE THE WEAPON SITS · BOTH HANDS FOLLOW IT",
                            ViewerCombatTarget.OtherHand => _setup.Placed ? "WHERE THE OTHER HAND SNAPS ON THE WEAPON" : "THE OTHER HAND ON THE ITEM",
                            _ => _setup.Placed ? "WHERE THE TRIGGER HAND SNAPS ON THE WEAPON"
                                : _setup.HandMovesOnWeapon ? "THE HAND ON THE GUN · THE GUN STAYS WHERE IT IS WHILE THE HAND MOVES"
                                : _setup.OneHandedHold ? "THE HAND ON THE GUN WHEN IT IS AIMED WITH ONE HAND (NO OTHER HAND) · ITS OWN, NOT THE TWO-HANDED AIM'S"
                                : "THE HAND ON THE ITEM, AS THE COMBAT STANCE HOLDS IT",
                        };
                        button = string.Empty;
                        break;
                    case ViewerHoldContext.Carry when _setup.MovesHand:
                        text = "THE LEFT ARM TAKES THE RIGHT ARM'S POSE, MIRRORED";
                        button = string.Empty;
                        break;
                    default:
                        text = own ? "LEFT HAS ITS OWN GRIP" : "LEFT = RIGHT, MIRRORED";
                        button = own ? "SHARE" : "SPLIT";
                        break;
                }

                if (sharedText.text != text)
                {
                    sharedText.text = text;
                }

                if (sharedButton.text != button)
                {
                    sharedButton.text = button;
                }

                SetShown(sharedButton, button.Length > 0);
            });

            // The numbers follow the top bar's AXES: LOCAL is the grip as it is stored, WORLD is where the edited thing is.
            Label positionCap = Txt(body, "POSITION  MM", "ih-cap", "ih-cap--field", "ih-hued");
            _refreshers.Add(() =>
            {
                bool world = _setup.NumbersWorld;
                string text = world ? $"POSITION  MM  ·  WORLD  ·  {_setup.WorldWhat}"
                    : _setup.MovesHand ? "POSITION  MM  ·  LOCAL  ·  ITEM ON THE BODY"
                    : _setup.MovesWeaponHand ? "POSITION  MM  ·  LOCAL  ·  WEAPON ON THE BODY"
                    : _setup.Context != ViewerHoldContext.Combat ? "POSITION  MM  ·  LOCAL  ·  ON THE ITEM"
                    : _setup.EditsWeapon ? $"POSITION  MM  ·  LOCAL  ·  IN THE {AnchorName(_setup.CombatAnchor)} FRAME"
                    : "POSITION  MM  ·  LOCAL  ·  HAND BONE ON THE ITEM";
                if (positionCap.text != text)
                {
                    positionCap.text = text;
                }

                SetNumberHue(positionCap, world);
            });
            VisualElement position = El(body, "ih-fields");
            Number(position, "X", "ih-num--x", () => GripPosition().x * 1000f, v => EditGrip(position: AxisSet(0, v / 1000f)), "0.0");
            Number(position, "Y", "ih-num--y", () => GripPosition().y * 1000f, v => EditGrip(position: AxisSet(1, v / 1000f)), "0.0");
            Number(position, "Z", "ih-num--z", () => GripPosition().z * 1000f, v => EditGrip(position: AxisSet(2, v / 1000f)), "0.0");
            Label rotationCap = Txt(body, "ROTATION  DEG", "ih-cap", "ih-cap--field", "ih-hued");
            _refreshers.Add(() =>
            {
                bool world = _setup.NumbersWorld;
                string text = world ? "ROTATION  DEG  ·  WORLD" : "ROTATION  DEG  ·  LOCAL";
                if (rotationCap.text != text)
                {
                    rotationCap.text = text;
                }

                SetNumberHue(rotationCap, world);
            });
            VisualElement rotation = El(body, "ih-fields");
            Number(rotation, "X", "ih-num--x", () => GripEuler().x, v => EditGrip(euler: EulerSet(0, v)), "0.0");
            Number(rotation, "Y", "ih-num--y", () => GripEuler().y, v => EditGrip(euler: EulerSet(1, v)), "0.0");
            Number(rotation, "Z", "ih-num--z", () => GripEuler().z, v => EditGrip(euler: EulerSet(2, v)), "0.0");
        }

        private static void SetNumberHue(VisualElement caption, bool world)
        {
            caption.EnableInClassList(HuePrefix + "local", !world);
            caption.EnableInClassList(HuePrefix + "world", world);
        }

        private static string AnchorName(HeldItemAnchor anchor) => anchor switch
        {
            HeldItemAnchor.Chest => "CHEST",
            HeldItemAnchor.Body => "BODY",
            _ => "HAND",
        };

        private static readonly string[] AnchorChoices = { "HAND", "CHEST", "BODY" };

        private static readonly string[] CombatTargets = { "WEAPON", "TRIGGER HAND", "OTHER HAND" };

        private static readonly string[] CarryTargets = { "ITEM + HAND", "GRIP ON ITEM" };
        private static readonly string[] PoseTargets = { "THIS ITEM", "PRESET" };

        /// <summary>
        /// A combat hold's two questions: what the weapon hangs from (the trigger hand, or placed on the chest or the body, with
        /// both hands reaching their grips on it), and what the gizmo and the numbers edit (the weapon, or one of the hands).
        /// </summary>
        private void BuildCombatHold(VisualElement body)
        {
            VisualElement combatOnly = El(body, "ih-combat-only");
            _refreshers.Add(() => SetShown(combatOnly, _setup.Context == ViewerHoldContext.Combat));

            VisualElement anchorHead = El(combatOnly, "ih-row-head");
            Txt(anchorHead, "WEAPON IS", "ih-cap");
            Spacer(anchorHead);
            VisualElement anchor = Segmented(anchorHead, AnchorChoices, () => (int)_setup.CombatAnchor, index => _setup.SetCombatAnchor((HeldItemAnchor)index), null, "ih-seg--small");
            Label anchorNote = Txt(combatOnly, string.Empty, "ih-note");
            _refreshers.Add(() =>
            {
                for (int i = 1; i < anchor.childCount; i++)
                {
                    anchor[i].EnableInClassList("is-off", !_setup.CanPlace);
                }

                string text = _setup.OneHandedHold ? (_setup.Edit.Kind == ViewerItemKind.Pistol
                        ? "ONE HAND: THE PISTOL HANGS FROM THE TRIGGER HAND BY ITS OWN GRIP, HELD OUT"
                        : "ONE HAND: THE GUN HANGS FROM THE TRIGGER HAND BY ITS OWN GRIP, FROM THE HIP")
                    : !_setup.CanPlace ? "ONLY GUNS CAN BE PLACED ON THE CHEST OR THE BODY"
                    : _setup.CombatAnchor switch
                    {
                        HeldItemAnchor.Chest => "PLACED ON THE CHEST · TURNS WITH THE AIM · BOTH HANDS REACH IT",
                        HeldItemAnchor.Body => "PLACED ON THE BODY · TURNS ONLY WITH IT · BOTH HANDS REACH IT",
                        _ => "HANGS FROM THE TRIGGER HAND · CHEST OR BODY PLACES IT ON ITS OWN",
                    };
                if (anchorNote.text != text)
                {
                    anchorNote.text = text;
                }
            });

            VisualElement targetHead = El(combatOnly, "ih-row-head");
            Txt(targetHead, "EDIT", "ih-cap");
            Spacer(targetHead);
            Segmented(targetHead, CombatTargets, () => (int)_setup.CombatTarget, index => _setup.SetCombatTarget((ViewerCombatTarget)index),
                new[] { null, "ih-seg__item--right", "ih-seg__item--left" }, "ih-seg--small");
        }

        private static readonly string[] ContextHues = { "carry", "throw", "combat", "point", "throwunder" };

        private static (string Name, string Text, string Tint) ContextText(ViewerHoldContext context) => context switch
        {
            ViewerHoldContext.Throw => ("THROW GRIP · ABOVE THE HEAD", "WHERE THE THROWING HAND HOLDS THE ITEM WHILE IT IS READIED AND THROWN FROM ABOVE THE HEAD", "throw"),
            ViewerHoldContext.ThrowUnder => ("THROW GRIP · BELOW THE WAIST", "WHERE THE THROWING HAND HOLDS THE ITEM WHILE IT IS READIED AND TOSSED FROM BELOW THE WAIST", "throwunder"),
            ViewerHoldContext.Point => ("POINT GRIP", "WHERE THE POINTING HAND HOLDS THE ITEM WHILE ITS ARM IS OUT", "point"),
            ViewerHoldContext.Combat => ("COMBAT GRIP", "WHERE THE HANDS HOLD THE ITEM IN A COMBAT STANCE", "combat"),
            _ => ("CARRY GRIP", "WHERE THE HANDS HOLD THE ITEM WHEN IT IS JUST CARRIED", "carry"),
        };

        /// <summary>The position the numbers show: the stored grip, or (AXES on WORLD) where the edited thing is in the world, metres.</summary>
        private Vector3 GripPosition()
        {
            if (_setup.Edit == null)
            {
                return Vector3.zero;
            }

            if (_setup.NumbersWorld)
            {
                return _setup.TryGetEditedWorld(out Vector3 world, out _) ? world : Vector3.zero;
            }

            return _setup.EditedGrip().Position;
        }

        private Vector3 GripEuler()
        {
            if (_setup.Edit == null)
            {
                return Vector3.zero;
            }

            Quaternion rotation = _setup.EditedGrip().Rotation;
            if (_setup.NumbersWorld)
            {
                rotation = _setup.TryGetEditedWorld(out _, out Quaternion world) ? world : Quaternion.identity;
            }

            return WrappedEuler(rotation);
        }

        private static Vector3 WrappedEuler(Quaternion rotation)
        {
            Vector3 euler = rotation.eulerAngles;
            return new Vector3(Mathf.DeltaAngle(0f, euler.x), Mathf.DeltaAngle(0f, euler.y), Mathf.DeltaAngle(0f, euler.z));
        }

        private Func<Vector3, Vector3> AxisSet(int axis, float value) => position =>
        {
            position[axis] = value;
            return position;
        };

        private Func<Vector3, Vector3> EulerSet(int axis, float value) => euler =>
        {
            euler[axis] = value;
            return euler;
        };

        /// <summary>Sets the edited hand's grip from a typed number: <paramref name="position"/> or <paramref name="euler"/> changes one component of it.</summary>
        private void EditGrip(Func<Vector3, Vector3> position = null, Func<Vector3, Vector3> euler = null)
        {
            if (_setup.Edit == null)
            {
                return;
            }

            if (_setup.NumbersWorld)
            {
                if (_setup.TryGetEditedWorld(out Vector3 worldPosition, out Quaternion worldRotation))
                {
                    _setup.SetEditedWorld(position != null ? position(worldPosition) : worldPosition,
                        euler != null ? Quaternion.Euler(euler(WrappedEuler(worldRotation))) : worldRotation);
                }

                return;
            }

            ItemGrip grip = _setup.EditedGrip();
            Vector3 newPosition = position != null ? position(grip.Position) : grip.Position;
            Quaternion newRotation = euler != null ? Quaternion.Euler(euler(GripEuler())) : grip.Rotation;
            _setup.SetEditedGrip(new ItemGrip(newPosition, newRotation));
        }

        // The hand pose of the hold shown ---------------------------------------------------------------------------------------

        private readonly float[] _bendLast = new float[ViewerHandPose.Fingers.Length];

        /// <summary>The title of the hand pose tab: the preset (the hold style's pose), the item's own carry pose, else the item's fingers in the hold shown.</summary>
        private string PoseTitle()
        {
            if (_setup.PoseShared)
            {
                return HoldName(_setup.Style) + " PRESET";
            }

            if (_setup.EditsCarryItem)
            {
                return "CARRY · ARM + FINGERS";
            }

            string hold = _setup.Situation switch
            {
                HeldItemSituation.ThrowOver => "THROW ABOVE",
                HeldItemSituation.ThrowUnder => "THROW BELOW",
                HeldItemSituation.Point => "POINT",
                _ => _setup.EditsOtherHandPose ? "AIM · OTHER HAND" : "AIM · HOLDING HAND",
            };
            // The arm row and the fingers under the title say what is edited; the title only says which hold and hand.
            return hold;
        }

        private void BuildPose(VisualElement body)
        {
            VisualElement title = El(body, "ih-row-head");
            Label style = Txt(title, string.Empty, "ih-pose-title");
            Spacer(title);
            Label shared = Txt(title, string.Empty, "ih-tag", "ih-tag--info");
            Label none = Txt(body, "THIS HOLD HAS NO ARM POSE IN THE GUIDE: THE ARM IS LEFT TO THE ANIMATION. PICK ANOTHER HOLD ON THE ITEM GRIP TAB.", "ih-note", "ih-note--warn");

            // The carry hold's pose is this item's own bones over the hold style's preset: either can be edited.
            VisualElement targetRow = El(body, "ih-row-head");
            Txt(targetRow, "EDIT", "ih-cap");
            Spacer(targetRow);
            Segmented(targetRow, PoseTargets, () => (int)_setup.PoseTarget, index => _setup.PoseTarget = (ViewerPoseTarget)index, null, "ih-seg--small");
            _refreshers.Add(() => SetShown(targetRow, _setup.Context == ViewerHoldContext.Carry));

            // Every hold but carrying has fingers of this item's own, over what the carry hold and the stance leave: set none, and they are left.
            VisualElement own = El(body, "ih-own");
            Label ownText = Txt(own, string.Empty, "ih-note");
            VisualElement ownButtons = El(own, "ih-own__buttons");
            Label fromCarry = Btn(ownButtons, "FROM CARRY", () => _setup.StartFromCarry(), "ih-btn--small");
            Label useBase = Btn(ownButtons, "USE BASE", () => _setup.UseBase(), "ih-btn--small");
            _refreshers.Add(() =>
            {
                bool carry = _setup.PoseShared;
                bool carryItem = _setup.EditsCarryItem;
                string text = PoseTitle();
                if (style.text != text)
                {
                    style.text = text;
                }

                int items = _setup.ItemsUsing(_setup.Style);
                string sharedText = carry ? (items == 1 ? "1 ITEM" : $"{items} ITEMS") : "THIS ITEM";
                string fromText = carryItem ? "COPY PRESET" : "FROM CARRY";
                string useText = carryItem ? "USE PRESET" : "USE BASE";
                if (fromCarry.text != fromText)
                {
                    fromCarry.text = fromText;
                }

                if (useBase.text != useText)
                {
                    useBase.text = useText;
                }
                if (shared.text != sharedText)
                {
                    shared.text = sharedText;
                }

                none.EnableInClassList("is-hidden", _setup.Context != ViewerHoldContext.Carry || _setup.PoseEditable);
                SetShown(own, !carry);
                string ownWanted = carryItem
                    ? _setup.HasOwnPose
                        ? "ARM, WRIST AND FINGERS OF ITS OWN: ONLY THE BONES YOU TURN ARE SET, THE REST FOLLOW THE PRESET"
                        : "NO POSE OF ITS OWN: " + _setup.BaseText + ". TURN A JOINT, MOVE THE ITEM WITH ITS HAND, OR COPY THE PRESET"
                    : _setup.HasOwnPose
                        ? "ARM TURNS AND FINGERS OF ITS OWN: ONLY THE BONES YOU TURN ARE SET, THE REST STAY AS THE BODY LEAVES THEM"
                        : "NOTHING SET: " + _setup.BaseText + ". TURN A JOINT, OR START FROM THE CARRY FINGERS";
                if (ownText.text != ownWanted)
                {
                    ownText.text = ownWanted;
                }

                useBase.EnableInClassList("is-off", !_setup.HasOwnPose);
                fromCarry.EnableInClassList("is-off", !_setup.PoseEditable || _setup.HandPose.PoseOf(_setup.Style) == null);
            });

            VisualElement picker = El(body, "ih-parts");
            _refreshers.Add(() => picker.EnableInClassList("is-off", !_setup.PoseEditable));
            Txt(picker, "PART  (OR CLICK A DOT IN THE VIEW)", "ih-cap");
            VisualElement gripRow = El(picker, "ih-part-row");
            Txt(gripRow, "HAND", "ih-part-name", "grp-grip");
            Part(gripRow, ViewerHandPose.Parts[0], "GRIP POINT");
            // Every hold has the arm to edit: the carry hold's is a pose (the preset's, or the item's over it); every other hold's is a turn
            // of the item's own on top of what the body does (the stance, the throw, the gesture), so the row says TURN there.
            VisualElement armRow = El(picker, "ih-part-row");
            Txt(armRow, "ARM", "ih-part-name", "grp-arm");
            Part(armRow, ViewerHandPose.Parts[1], "UPPER");
            Part(armRow, ViewerHandPose.Parts[2], "FORE");
            Part(armRow, ViewerHandPose.Parts[3], "WRIST");

            // The grip point belongs to the preset: the other holds' grips are the item's, on the Item grip tab.
            _refreshers.Add(() => SetShown(gripRow, _setup.PoseShared));
            for (int f = 0; f < ViewerHandPose.Fingers.Length; f++)
            {
                BuildFingerRow(picker, f);
            }

            BuildPartFields(body);
        }

        private void Part(VisualElement row, HandPart part, string label, string extra = null)
        {
            Label chip = Btn(row, label, () => _setup.SelectPart(part), "ih-part", "grp-" + part.Group.ToLowerInvariant(), extra);
            _refreshers.Add(() =>
            {
                chip.EnableInClassList("is-on", _setup.SelectedPart == part);
                chip.EnableInClassList("is-off", !_setup.PartAvailable(part));
            });
        }

        private void BuildFingerRow(VisualElement picker, int finger)
        {
            VisualElement row = El(picker, "ih-part-row");
            string group = ViewerHandPose.FingerLabels[finger];
            Txt(row, group.ToUpperInvariant(), "ih-part-name", "grp-" + group.ToLowerInvariant());
            foreach (HandPart part in ViewerHandPose.Parts)
            {
                if (part.Group == group)
                {
                    Part(row, part, part.Joint.ToString());
                }
            }

            // A spring: drag it to bend the whole finger, and it comes back to the middle.
            Slider bend = new(-40f, 40f) { showInputField = false };
            bend.AddToClassList("ih-bend");
            bend.AddToClassList("grp-" + group.ToLowerInvariant());
            bend.RegisterValueChangedCallback(change =>
            {
                float step = change.newValue - _bendLast[finger];
                _bendLast[finger] = change.newValue;
                _setup.CurlFinger(finger, step);
            });
            bend.RegisterCallback<PointerCaptureOutEvent>(_ =>
            {
                _bendLast[finger] = 0f;
                bend.SetValueWithoutNotify(0f);
            });
            row.Add(bend);

            // A rig without this finger's bones has nothing to bend.
            _refreshers.Add(() =>
            {
                bool any = false;
                foreach (HandPart part in ViewerHandPose.Parts)
                {
                    any |= part.Group == group && _setup.PartAvailable(part);
                }

                row.EnableInClassList("is-hidden", !any);
            });
        }

        private void BuildPartFields(VisualElement body)
        {
            VisualElement head = El(body, "ih-row-head");
            Label title = Txt(head, string.Empty, "ih-part-title");
            Spacer(head);
            Btn(head, "RESET PART", () => _setup.RevertPart(_setup.SelectedPart), "ih-btn--small");

            Label rotationCap = Txt(body, "ROTATION  DEG  (LEFT ARM MIRRORS)", "ih-cap", "ih-cap--field");
            const string rotationText = "ROTATION  DEG  (LEFT ARM MIRRORS)";
            const string turnText = "TURN ON TOP OF BODY  DEG  (LEFT MIRRORS)";
            VisualElement rotation = El(body, "ih-fields");
            Number(rotation, "X", "ih-num--x", () => PartEuler().x, v => EditPart(0, v), "0.0");
            Number(rotation, "Y", "ih-num--y", () => PartEuler().y, v => EditPart(1, v), "0.0");
            Number(rotation, "Z", "ih-num--z", () => PartEuler().z, v => EditPart(2, v), "0.0");
            Label gripCap = Txt(body, "GRIP POINT  MM  (UNDER THE HAND BONE)", "ih-cap", "ih-cap--field");
            VisualElement grip = El(body, "ih-fields");
            Number(grip, "X", "ih-num--x", () => GripPoint().x * 1000f, v => EditGripPoint(0, v / 1000f), "0.0");
            Number(grip, "Y", "ih-num--y", () => GripPoint().y * 1000f, v => EditGripPoint(1, v / 1000f), "0.0");
            Number(grip, "Z", "ih-num--z", () => GripPoint().z * 1000f, v => EditGripPoint(2, v / 1000f), "0.0");
            string titleGroup = null;
            _refreshers.Add(() =>
            {
                HandPart part = _setup.SelectedPart;
                bool isGrip = part.IsGrip;
                string text = part.IsFinger ? $"{part.Group.ToUpperInvariant()} JOINT {part.Joint}" : part.Label.ToUpperInvariant();
                if (title.text != text)
                {
                    title.text = text;
                }

                string group = "grp-" + part.Group.ToLowerInvariant();
                if (group != titleGroup)
                {
                    if (titleGroup != null)
                    {
                        title.RemoveFromClassList(titleGroup);
                    }

                    title.AddToClassList(group);
                    titleGroup = group;
                }

                string capText = _setup.IsArmTurn(part) ? turnText : rotationText;
                if (rotationCap.text != capText)
                {
                    rotationCap.text = capText;
                }

                SetShown(rotationCap, !isGrip);
                SetShown(rotation, !isGrip);
                SetShown(gripCap, isGrip);
                SetShown(grip, isGrip);
                rotation.SetEnabled(_setup.PoseEditable);
                grip.SetEnabled(_setup.PoseEditable);
            });
        }

        private Vector3 PartEuler()
        {
            if (!_setup.TryGetPartRotation(_setup.SelectedPart, out Quaternion rotation))
            {
                return Vector3.zero;
            }

            Vector3 euler = rotation.eulerAngles;
            return new Vector3(Mathf.DeltaAngle(0f, euler.x), Mathf.DeltaAngle(0f, euler.y), Mathf.DeltaAngle(0f, euler.z));
        }

        private void EditPart(int axis, float value)
        {
            Vector3 euler = PartEuler();
            euler[axis] = value;
            _setup.SetPartRotation(_setup.SelectedPart, Quaternion.Euler(euler));
        }

        private Vector3 GripPoint() => _setup.TryGetGripPoint(out Vector3 point) ? point : Vector3.zero;

        private void EditGripPoint(int axis, float value)
        {
            Vector3 point = GripPoint();
            point[axis] = value;
            _setup.SetGripPoint(point);
        }

        // Revert, save and what the last save said ---------------------------------------------------------------------------------

        private void BuildActions(VisualElement plate)
        {
            VisualElement compare = El(plate, "ih-compare");
            Txt(compare, "COMPARE", "ih-cap", "ih-compare__cap");
            VisualElement seg = Segmented(compare, new[] { "PENDING", "SAVED", "SPLIT" }, () => (int)_setup.Compare,
                index => _setup.Compare = (ViewerHoldCompare)index, new[] { "ih-hue-pending", "ih-hue-saved", "ih-hue-split" }, "ih-compare__seg");
            Label compareNote = Txt(plate, string.Empty, "ih-note", "ih-compare__note");
            _refreshers.Add(() =>
            {
                bool nothing = _setup.DirtyCount() == 0;
                bool carry = _setup.Context == ViewerHoldContext.Carry;
                seg.EnableInClassList("is-locked", !carry);
                string text = !carry ? "COMPARE IS FOR THE CARRY HOLD"
                    : _setup.Compare == ViewerHoldCompare.Pending ? string.Empty
                    : nothing ? "NOTHING PENDING: THE SAVED HOLD LOOKS THE SAME"
                    : _setup.Compare == ViewerHoldCompare.Saved ? "THE SAVED GRIPS, HOLD AND HAND POSE ON BOTH HANDS"
                    : "RIGHT HAND PENDING  ·  LEFT HAND SAVED";
                if (compareNote.text != text)
                {
                    compareNote.text = text;
                }

                SetShown(compareNote, text.Length > 0);
            });

            VisualElement actions = El(plate, "ih-actions");
            Label revert = Btn(actions, "REVERT", () =>
            {
                if (_setup.Tab == ViewerHoldTab.Grip)
                {
                    _setup.Revert();
                }
                else
                {
                    _setup.RevertPose();
                }
            }, "ih-btn--wide", "ih-hue-revert");
            Label save = Btn(actions, "SAVE", () =>
            {
                if (_setup.Tab == ViewerHoldTab.Grip)
                {
                    _setup.SaveGripTab();
                }
                else if (!_setup.PoseShared)
                {
                    if (_setup.Edit != null)
                    {
                        _setup.Save(_setup.Edit);
                    }
                }
                else
                {
                    _setup.SavePose();
                }
            }, "ih-btn--wide", "ih-btn--primary");
            Label all = Btn(actions, "SAVE ALL", () => _setup.SaveAll(), "ih-btn--wide");
            Label status = Txt(plate, string.Empty, "ih-status");
            _refreshers.Add(() =>
            {
                bool grip = _setup.Tab == ViewerHoldTab.Grip;
                bool dirty = grip ? _setup.GripTabDirty
                    : _setup.PoseShared ? _setup.HandPose.IsDirty(_setup.Style)
                    : _setup.Situation is { } situation && _setup.Edit != null && _setup.Edit.HandPoseDirty(situation, _setup.EditsOtherHandPose);
                revert.text = grip ? "REVERT ITEM" : "REVERT POSE";
                save.text = grip ? "SAVE ITEM" : "SAVE POSE";
                revert.EnableInClassList("is-off", !dirty);
                save.EnableInClassList("is-off", !dirty);
                int count = _setup.DirtyCount();
                all.text = count > 0 ? $"SAVE ALL {count}" : "SAVE ALL";
                all.EnableInClassList("is-off", count == 0);

                string text = _setup.Status ?? string.Empty;
                if (status.text != text)
                {
                    status.text = text;
                }

                status.EnableInClassList("is-ok", _setup.StatusKind == ViewerStatusKind.Ok);
                status.EnableInClassList("is-error", _setup.StatusKind == ViewerStatusKind.Error);
                status.EnableInClassList("is-hidden", text.Length == 0);
            });
        }
    }
}
