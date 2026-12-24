using System;
using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Tile.MapEditor;
using UnityEngine;
using UnityEngine.UIElements;
using static SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerHoldWidgets;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// The right-hand panel of the Item holds mode: the chosen item, its grip and hold on one tab and the hand pose of the same
    /// hold on the other (<see cref="ViewerHoldPosePanel"/>), the two-guns setting, copy and paste, compare, revert and save.
    /// </summary>
    internal sealed class ViewerHoldEditorPanel
    {
        private readonly ViewerHoldSetup _setup;
        private readonly ViewerHoldWidgets _ui;
        private readonly List<Action> _refreshers;
        private readonly ViewerHoldPosePanel _pose;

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
        private VisualElement _seatBody;
        private readonly ViewerSeatPanel _seats;

        internal ViewerHoldEditorPanel(ViewerHoldSetup setup, ViewerHoldWidgets ui)
        {
            _setup = setup;
            _ui = ui;
            _refreshers = ui.Refreshers;
            _pose = new ViewerHoldPosePanel(setup, ui);
            _seats = new ViewerSeatPanel(setup, ui);
        }

        /// <summary>Builds the editor plate on <paramref name="root"/>.</summary>
        internal void Build(VisualElement root)
        {
            VisualElement plate = El(root, "ih-plate", "ih-editor");
            _refreshers.Add(() => SetShown(plate, !_setup.ActionsMode));
            BuildObjectsHeader(plate);
            int itemFirst = plate.childCount;
            BuildHeader(plate);
            BuildModeBanner(plate);
            BuildDual(plate);
            VisualElement tabs = El(plate, "ih-tabs");
            Tab(tabs, "ITEM GRIP", ViewerHoldTab.Grip, () => _setup.Edit != null && _setup.Edit.GripsDirty, "ih-hue-grip");
            Tab(tabs, "HAND POSE", ViewerHoldTab.Pose, () => _setup.HandPose.AnyDirty || (_setup.Edit != null && _setup.Edit.HandPosesDirty), "ih-hue-pose");
            BuildClipboard(plate);

            // The item's header, tags, banner, two guns, tabs and clipboard aren't the Objects mode's (after their own refreshers, so this wins).
            List<VisualElement> itemParts = new();
            for (int i = itemFirst; i < plate.childCount; i++)
            {
                itemParts.Add(plate[i]);
            }

            _refreshers.Add(() =>
            {
                if (_setup.ObjectsMode)
                {
                    foreach (VisualElement part in itemParts)
                    {
                        SetShown(part, false);
                    }
                }
            });

            ScrollView scroll = new(ScrollViewMode.Vertical);
            scroll.AddToClassList("ih-scroll");
            plate.Add(scroll);
            _gripBody = El(scroll.contentContainer, "ih-body");
            _poseBody = El(scroll.contentContainer, "ih-body");
            _seatBody = El(scroll.contentContainer, "ih-body");
            BuildGrip(_gripBody);
            _pose.Build(_poseBody);
            _seats.Build(_seatBody);
            _refreshers.Add(() =>
            {
                SetShown(_gripBody, _setup.Tab == ViewerHoldTab.Grip);
                SetShown(_poseBody, _setup.Tab == ViewerHoldTab.Pose);
                SetShown(_seatBody, _setup.Tab == ViewerHoldTab.Objects);
                scroll.EnableInClassList("is-locked", !_setup.Target.Editing && _setup.Tab != ViewerHoldTab.Objects);
            });

            BuildActions(plate);
        }

        /// <summary>The Objects mode's own head: its name and the way to the other modes.</summary>
        private void BuildObjectsHeader(VisualElement plate)
        {
            VisualElement head = El(plate, "ih-title-row");
            Txt(head, "OBJECTS", "ih-name");
            _refreshers.Add(() => SetShown(head, _setup.ObjectsMode));
        }

        /// <summary>The viewer's modes in the order the switch shows them.</summary>
        private static readonly ViewerMode[] SwitchModes = { ViewerMode.Animation, ViewerMode.ItemHolds, ViewerMode.Actions, ViewerMode.Objects };

        /// <summary>TESTS, ITEMS, ACTIONS and OBJECTS: the viewer's modes, from any panel.</summary>
        internal static void ModeSwitch(ViewerHoldWidgets ui, ViewerHoldSetup setup, VisualElement parent)
        {
            ui.Segmented(parent, new[] { "TESTS", "ITEMS", "ACTIONS", "OBJECTS" }, () => Array.IndexOf(SwitchModes, setup.Mode), index =>
            {
                if (SwitchModes[index] != setup.Mode)
                {
                    setup.SetMode(SwitchModes[index]);
                }
            }, new[] { null, null, "ih-hue-actions", "ih-hue-objects" }, "ih-seg--modes");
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
                string text = _setup.Tab == ViewerHoldTab.Objects ? null : _setup.Target.EditBlock;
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
            _refreshers.Add(() => SetShown(clip, _setup.Tab != ViewerHoldTab.Objects));
            Label copy = Btn(clip, "COPY", () => _setup.Clipboard.Copy(), "ih-btn--small", "ih-hue-copy");
            Label paste = Btn(clip, "PASTE", () => _setup.Clipboard.Paste(), "ih-btn--small", "ih-hue-paste");
            Label text = Txt(clip, string.Empty, "ih-clip__text");
            _refreshers.Add(() =>
            {
                copy.EnableInClassList("is-off", !_setup.Clipboard.CanCopy);
                paste.EnableInClassList("is-off", !_setup.Clipboard.CanPaste);
                string label = _setup.Clipboard.ClipLabel;
                string wanted = label == null ? "CTRL+C COPY  ·  CTRL+V PASTE" : _setup.Clipboard.PasteBlock ?? label;
                if (text.text != wanted)
                {
                    text.text = wanted;
                }

                // A clipboard that cannot be pasted here says why, in the warning colour; a pasteable one names what it holds.
                text.EnableInClassList("is-warn", label != null && _setup.Clipboard.PasteBlock != null);
                text.EnableInClassList("is-held", label != null && _setup.Clipboard.PasteBlock == null);
            });
            BuildCopyAll(plate);
        }

        private void BuildCopyAll(VisualElement plate)
        {
            VisualElement clip = El(plate, "ih-clip");
            _refreshers.Add(() => SetShown(clip, _setup.Tab != ViewerHoldTab.Objects));
            Label copy = Btn(clip, "COPY ALL", () => _setup.Clipboard.CopyAll(), "ih-btn--small", "ih-hue-copy");
            Label paste = Btn(clip, "PASTE ALL", () => _setup.Clipboard.PasteAll(), "ih-btn--small", "ih-hue-paste");
            Label text = Txt(clip, string.Empty, "ih-clip__text");
            _refreshers.Add(() =>
            {
                string item = _setup.Clipboard.AllItem;
                copy.EnableInClassList("is-off", !_setup.Target.HasItem);
                paste.EnableInClassList("is-off", item == null || !_setup.Target.HasItem);
                string wanted = item == null ? "EVERY HOLD OF THE ITEM" : $"ALL OF {item.ToUpperInvariant()}";
                if (text.text != wanted)
                {
                    text.text = wanted;
                }

                text.EnableInClassList("is-held", item != null);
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
                (string name, string text, string tint) = ContextText(_setup.Target.Context);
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
            _refreshers.Add(() => SetShown(carryOnly, _setup.Target.Context == ViewerHoldContext.Carry));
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

            // The item's own actions, from its carry hold.
            VisualElement acts = El(carryOnly, "ih-actions");
            Label drink = Btn(acts, "DRINK", () => _setup.Actions.OpenItemAction(ViewerBasicActionKind.Drink, _setup.Edit.Prefab),
                "ih-btn--wide", "ih-hue-actions");
            Label open = Btn(acts, "OPEN", () => _setup.Actions.OpenItemAction(ViewerBasicActionKind.Open, _setup.Edit.Prefab),
                "ih-btn--wide", "ih-hue-actions");
            _refreshers.Add(() =>
            {
                GameObject prefab = _setup.Edit?.Prefab;
                bool drinks = ViewerItemClips.Can(ViewerBasicActionKind.Drink, prefab);
                bool opens = ViewerItemClips.Can(ViewerBasicActionKind.Open, prefab);
                SetShown(acts, drinks || opens);
                SetShown(drink, drinks);
                SetShown(open, opens);
            });

            // What the gizmo moves in the carry hold: the item with its hand (the arm follows), or the item in the hand.
            VisualElement moveHead = El(carryOnly, "ih-row-head");
            Txt(moveHead, "EDIT", "ih-cap");
            Spacer(moveHead);
            _ui.Segmented(moveHead, CarryTargets, () => (int)_setup.CarryTarget, index => _setup.CarryTarget = (ViewerCarryTarget)index, null, "ih-seg--small");
            Label moveNote = Txt(carryOnly, string.Empty, "ih-note");
            _refreshers.Add(() =>
            {
                string text;
                if (_setup.Target.MovesHand)
                {
                    text = $"MOVES THE ITEM AND ITS HAND TOGETHER: THE ARM FOLLOWS · THIS ITEM'S OWN ARM, OVER THE {HoldName(_setup.Style)} PRESET";
                }
                else if (_setup.Target.MovesHandOnItem)
                {
                    text = "MOVES AND TURNS THE HAND, THE ITEM STAYS PUT · THIS ITEM'S OWN ARM AND GRIP";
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
            VisualElement handSwitch = _ui.Segmented(gripHead, new[] { "RIGHT", "LEFT" }, () => _setup.EditLeft ? 1 : 0, index => _setup.EditLeft = index == 1,
                new[] { "ih-seg__item--right", "ih-seg__item--left" }, "ih-seg--small");
            // A combat hold picks what it edits (the weapon or a hand) in its own row, in terms of the weapon, not of left and right.
            _refreshers.Add(() => SetShown(handSwitch, _setup.Target.Context != ViewerHoldContext.Combat));
            _refreshers.Add(() =>
            {
                string hand = _setup.EditLeft ? "LEFT HAND" : "RIGHT HAND";
                string text = _setup.Target.Context switch
                {
                    ViewerHoldContext.Throw => $"THROW ABOVE · {hand}",
                    ViewerHoldContext.ThrowUnder => $"THROW BELOW · {hand}",
                    ViewerHoldContext.Point => $"POINT GRIP · {hand}",
                    ViewerHoldContext.Combat when _setup.Target.EditsSpread => "TWO GUNS · HAND SPREAD",
                    ViewerHoldContext.Combat => _setup.Target.CombatTarget switch
                    {
                        ViewerCombatTarget.Weapon => _setup.Target.MovesWeaponHand ? "WEAPON + HAND · TRIGGER HAND" : $"WEAPON PLACE · ON THE {AnchorName(_setup.Target.CombatAnchor)}",
                        ViewerCombatTarget.OtherHand => "COMBAT GRIP · OTHER HAND",
                        _ => _setup.Target.OneHandedHold ? "ONE-HANDED GRIP · TRIGGER HAND" : _setup.Target.IsGun ? "TWO-HANDED GRIP · TRIGGER HAND" : "COMBAT GRIP · TRIGGER HAND",
                    },
                    _ => _setup.Target.MovesHand ? $"ITEM + HAND · {hand}" : _setup.Target.MovesHandOnItem ? $"HAND · {hand}" : $"GRIP · {hand}",
                };
                if (gripTitle.text != text)
                {
                    gripTitle.text = text;
                }
            });

            VisualElement shared = El(body, "ih-share");
            Label sharedText = Txt(shared, string.Empty, "ih-note", "ih-share__text");
            Label sharedButton = Btn(shared, string.Empty, () => _setup.Grips.ToggleShare(), "ih-btn--small");
            _refreshers.Add(() =>
            {
                ViewerHoldEdit edit = _setup.Edit;
                bool own = edit != null && edit.LeftOwn;
                string text;
                string button;
                switch (_setup.Target.Context)
                {
                    case ViewerHoldContext.Throw:
                        bool has = edit != null && edit.HasOwnGrip(ViewerHoldContext.Throw);
                        text = has ? "OWN THROW GRIP, LEFT MIRRORED" : "NO THROW GRIP: THE CARRY GRIP IS USED UNTIL YOU MOVE IT";
                        button = has ? "USE CARRY" : string.Empty;
                        break;
                    case ViewerHoldContext.ThrowUnder:
                        bool hasUnder = edit != null && edit.HasOwnGrip(ViewerHoldContext.ThrowUnder);
                        text = hasUnder ? "OWN GRIP FROM BELOW, LEFT MIRRORED"
                            : edit != null && edit.HasOwnGrip(ViewerHoldContext.Throw) ? "NO GRIP OF ITS OWN: THE THROW GRIP FROM ABOVE IS USED UNTIL YOU MOVE IT"
                            : "NO GRIP OF ITS OWN: THE CARRY GRIP IS USED UNTIL YOU MOVE IT";
                        button = hasUnder ? "USE ABOVE" : string.Empty;
                        break;
                    case ViewerHoldContext.Point:
                        bool hasPoint = edit != null && edit.HasOwnGrip(ViewerHoldContext.Point);
                        text = hasPoint ? "OWN POINT GRIP, LEFT MIRRORED" : "NO POINT GRIP: THE CARRY GRIP IS USED UNTIL YOU MOVE IT";
                        button = hasPoint ? "USE CARRY" : string.Empty;
                        break;
                    case ViewerHoldContext.Combat when _setup.Target.EditsSpread:
                        text = "DRAG TO MOVE BOTH HANDS: OUT, DOWN OR AHEAD · THE NUMBERS ARE IN THE TWO GUNS SECTION";
                        button = string.Empty;
                        break;
                    case ViewerHoldContext.Combat:
                        text = _setup.Target.CombatTarget switch
                        {
                            ViewerCombatTarget.Weapon => _setup.Target.MovesWeaponHand
                                ? "THE WEAPON MOVES WITH ITS HAND · THE ARM TURNS ARE THIS ITEM'S AIM HAND POSE"
                                : "WHERE THE WEAPON SITS · BOTH HANDS FOLLOW IT",
                            ViewerCombatTarget.OtherHand => _setup.Target.Placed ? "WHERE THE OTHER HAND SNAPS ON THE WEAPON" : "THE OTHER HAND ON THE ITEM",
                            _ => _setup.Target.Placed ? "WHERE THE TRIGGER HAND SNAPS ON THE WEAPON"
                                : _setup.Target.HandMovesOnWeapon ? "THE HAND ON THE GUN · THE GUN STAYS WHERE IT IS WHILE THE HAND MOVES"
                                : _setup.Target.OneHandedHold ? "THE HAND ON THE GUN WHEN IT IS AIMED WITH ONE HAND (NO OTHER HAND) · ITS OWN, NOT THE TWO-HANDED AIM'S"
                                : "THE HAND ON THE ITEM, AS THE COMBAT STANCE HOLDS IT",
                        };
                        button = string.Empty;
                        break;
                    case ViewerHoldContext.Carry when _setup.Target.MovesHand || _setup.Target.MovesHandOnItem:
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
                bool world = _setup.Grips.NumbersWorld;
                string text = world ? $"POSITION  MM  ·  WORLD  ·  {_setup.Grips.WorldWhat}"
                    : _setup.Target.MovesHand ? "POSITION  MM  ·  LOCAL  ·  ITEM ON THE BODY"
                    : _setup.Target.MovesHandOnItem ? "POSITION  MM  ·  LOCAL  ·  HAND ON THE ITEM"
                    : _setup.Target.MovesWeaponHand ? "POSITION  MM  ·  LOCAL  ·  WEAPON ON THE BODY"
                    : _setup.Target.Context != ViewerHoldContext.Combat ? "POSITION  MM  ·  LOCAL  ·  ON THE ITEM"
                    : _setup.Target.EditsWeapon ? $"POSITION  MM  ·  LOCAL  ·  IN THE {AnchorName(_setup.Target.CombatAnchor)} FRAME"
                    : "POSITION  MM  ·  LOCAL  ·  HAND BONE ON THE ITEM";
                if (positionCap.text != text)
                {
                    positionCap.text = text;
                }

                SetNumberHue(positionCap, world);
            });
            VisualElement position = El(body, "ih-fields");
            _ui.Number(position, "X", "ih-num--x", () => GripPosition().x * 1000f, v => EditGrip(position: AxisSet(0, v / 1000f)), "0.0");
            _ui.Number(position, "Y", "ih-num--y", () => GripPosition().y * 1000f, v => EditGrip(position: AxisSet(1, v / 1000f)), "0.0");
            _ui.Number(position, "Z", "ih-num--z", () => GripPosition().z * 1000f, v => EditGrip(position: AxisSet(2, v / 1000f)), "0.0");
            Label rotationCap = Txt(body, "ROTATION  DEG", "ih-cap", "ih-cap--field", "ih-hued");
            _refreshers.Add(() =>
            {
                bool world = _setup.Grips.NumbersWorld;
                string text = world ? "ROTATION  DEG  ·  WORLD" : "ROTATION  DEG  ·  LOCAL";
                if (rotationCap.text != text)
                {
                    rotationCap.text = text;
                }

                SetNumberHue(rotationCap, world);
            });
            VisualElement rotation = El(body, "ih-fields");
            _ui.Number(rotation, "X", "ih-num--x", () => GripEuler().x, v => EditGrip(euler: EulerSet(0, v)), "0.0");
            _ui.Number(rotation, "Y", "ih-num--y", () => GripEuler().y, v => EditGrip(euler: EulerSet(1, v)), "0.0");
            _ui.Number(rotation, "Z", "ih-num--z", () => GripEuler().z, v => EditGrip(euler: EulerSet(2, v)), "0.0");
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

        private static readonly string[] CarryTargets = { "ITEM + HAND", "GRIP ON ITEM", "HAND" };

        /// <summary>
        /// A combat hold's two questions: what the weapon hangs from (the trigger hand, or placed on the chest or the body, with
        /// both hands reaching their grips on it), and what the gizmo and the numbers edit (the weapon, or one of the hands).
        /// </summary>
        private void BuildCombatHold(VisualElement body)
        {
            VisualElement combatOnly = El(body, "ih-combat-only");
            _refreshers.Add(() => SetShown(combatOnly, _setup.Target.Context == ViewerHoldContext.Combat));

            VisualElement anchorHead = El(combatOnly, "ih-row-head");
            Txt(anchorHead, "WEAPON IS", "ih-cap");
            Spacer(anchorHead);
            VisualElement anchor = _ui.Segmented(anchorHead, AnchorChoices, () => (int)_setup.Target.CombatAnchor, index => _setup.Grips.SetCombatAnchor((HeldItemAnchor)index), null, "ih-seg--small");
            Label anchorNote = Txt(combatOnly, string.Empty, "ih-note");
            _refreshers.Add(() =>
            {
                for (int i = 1; i < anchor.childCount; i++)
                {
                    anchor[i].EnableInClassList("is-off", !_setup.Target.CanPlace);
                }

                string text = _setup.Target.OneHandedHold ? (_setup.Edit.Kind == ViewerItemKind.Pistol
                        ? "ONE HAND: THE PISTOL HANGS FROM THE TRIGGER HAND BY ITS OWN GRIP, HELD OUT"
                        : "ONE HAND: THE GUN HANGS FROM THE TRIGGER HAND BY ITS OWN GRIP, FROM THE HIP")
                    : !_setup.Target.CanPlace ? "ONLY GUNS CAN BE PLACED ON THE CHEST OR THE BODY"
                    : _setup.Target.CombatAnchor switch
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
            _ui.Segmented(targetHead, CombatTargets, () => (int)_setup.Target.CombatTarget, index => _setup.Grips.SetCombatTarget((ViewerCombatTarget)index),
                new[] { null, "ih-seg__item--right", "ih-seg__item--left" }, "ih-seg--small");

            // The torso aim turns the chest until the muzzle is on the aim again, so most of a chest-placed gun's turn comes back
            // (6 deg about up kept 0.7) and shows as the chest turned behind it.
            Label turnNote = Txt(combatOnly, "AIM KEEPS THE MUZZLE ON TARGET · TURNING IT TURNS THE CHEST INSTEAD", "ih-note");
            _refreshers.Add(() => SetShown(turnNote, _setup.Target.CombatTarget == ViewerCombatTarget.Weapon && _setup.Target.CombatAnchor == HeldItemAnchor.Chest));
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

            if (_setup.Grips.NumbersWorld)
            {
                return _setup.Grips.TryGetEditedWorld(out Vector3 world, out _) ? world : Vector3.zero;
            }

            return _setup.Grips.EditedGrip().Position;
        }

        /// <summary>The angles the grip's rotation boxes show: the typed ones while they still make the rotation (none flip past 90°).</summary>
        private readonly ViewerEulerReadout _gripAngles = new();

        private Vector3 GripEuler()
        {
            if (_setup.Edit == null)
            {
                return Vector3.zero;
            }

            Quaternion rotation = _setup.Grips.EditedGrip().Rotation;
            if (_setup.Grips.NumbersWorld)
            {
                rotation = _setup.Grips.TryGetEditedWorld(out _, out Quaternion world) ? world : Quaternion.identity;
            }

            return _gripAngles.Read(rotation);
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

            if (_setup.Grips.NumbersWorld)
            {
                if (_setup.Grips.TryGetEditedWorld(out Vector3 worldPosition, out Quaternion worldRotation))
                {
                    _setup.Grips.SetEditedWorld(position != null ? position(worldPosition) : worldPosition,
                        euler != null ? NewAngles(euler, worldRotation) : worldRotation);
                }

                return;
            }

            ItemGrip grip = _setup.Grips.EditedGrip();
            Vector3 newPosition = position != null ? position(grip.Position) : grip.Position;
            Quaternion newRotation = euler != null ? NewAngles(euler, grip.Rotation) : grip.Rotation;
            _setup.Grips.SetEditedGrip(new ItemGrip(newPosition, newRotation));
        }

        /// <summary>The rotation one changed angle gives, from the angles the boxes show (kept for the next box, so they go on from it).</summary>
        private Quaternion NewAngles(Func<Vector3, Vector3> euler, Quaternion current)
        {
            Vector3 angles = euler(_gripAngles.Read(current));
            _gripAngles.Remember(angles);
            return Quaternion.Euler(angles);
        }

        // The two guns ---------------------------------------------------------------------------------------------------------

        private static readonly string[] DualKinds = { "MIRRORED", "CUSTOM" };

        private void BuildDual(VisualElement plate)
        {
            VisualElement dual = El(plate, "ih-dual");
            VisualElement head = El(dual, "ih-row-head");
            Txt(head, "TWO GUNS", "ih-cap");
            Spacer(head);
            _ui.Segmented(head, DualKinds, () => _setup.Grips.DualCustom ? 1 : 0, index => _setup.Grips.SetDualCustom(index == 1), null, "ih-seg--small");
            Label note = Txt(dual, string.Empty, "ih-note");
            Txt(dual, "HAND SPREAD  MM  ·  SIDE  DROP  REACH", "ih-cap", "ih-cap--field");
            VisualElement fields = El(dual, "ih-fields");
            _ui.Number(fields, "S", "ih-num--x", () => _setup.Grips.DualOffset.x * 1000f, v => SetDualOffset(0, v), "0");
            _ui.Number(fields, "D", "ih-num--y", () => _setup.Grips.DualOffset.y * 1000f, v => SetDualOffset(1, v), "0");
            _ui.Number(fields, "R", "ih-num--z", () => _setup.Grips.DualOffset.z * 1000f, v => SetDualOffset(2, v), "0");
            VisualElement buttons = El(dual, "ih-own__buttons");
            Label seed = Btn(buttons, "FROM ONE-HANDED", () => _setup.Grips.StartDualFromOneHanded(), "ih-btn--small");
            _refreshers.Add(() =>
            {
                SetShown(dual, _setup.Target.CanSetDual);
                bool custom = _setup.Grips.DualCustom;
                string text = custom
                    ? "EACH HAND HAS ITS OWN POSE (HAND POSE TAB, BOTH HANDS SHOWN); A HAND WITH NONE KEEPS THE ONE-HANDED AIM'S"
                    : "THE SECOND GUN IS HELD AS THE FIRST, MIRRORED. CUSTOM GIVES EACH HAND ITS OWN POSE";
                if (_setup.Hands != ViewerHands.Both)
                {
                    text += "  ·  SHOW BOTH HANDS TO SEE TWO GUNS";
                }

                if (note.text != text)
                {
                    note.text = text;
                }

                SetShown(buttons, custom);
            });
        }

        private void SetDualOffset(int axis, float millimetres)
        {
            Vector3 offset = _setup.Grips.DualOffset;
            offset[axis] = millimetres / 1000f;
            _setup.Grips.SetDualOffset(offset);
        }

        // Revert, save and what the last save said ---------------------------------------------------------------------------------

        private void BuildActions(VisualElement plate)
        {
            VisualElement compare = El(plate, "ih-compare");
            Txt(compare, "COMPARE", "ih-cap", "ih-compare__cap");
            VisualElement seg = _ui.Segmented(compare, new[] { "PENDING", "SAVED", "SPLIT" }, () => (int)_setup.Stage.Compare,
                index => _setup.Stage.Compare = (ViewerHoldCompare)index, new[] { "ih-hue-pending", "ih-hue-saved", "ih-hue-split" }, "ih-compare__seg");
            Label compareNote = Txt(plate, string.Empty, "ih-note", "ih-compare__note");
            _refreshers.Add(() =>
            {
                SetShown(compare, _setup.Tab != ViewerHoldTab.Objects);
                bool nothing = _setup.DirtyCount() == 0;
                bool carry = _setup.Target.Context == ViewerHoldContext.Carry || _setup.Tab == ViewerHoldTab.Objects;
                seg.EnableInClassList("is-locked", !carry);
                string text = !carry ? "COMPARE IS FOR THE CARRY HOLD"
                    : _setup.Stage.Compare == ViewerHoldCompare.Pending ? string.Empty
                    : nothing ? "NOTHING PENDING: THE SAVED HOLD LOOKS THE SAME"
                    : _setup.Stage.Compare == ViewerHoldCompare.Saved ? "THE SAVED GRIPS, HOLD AND HAND POSE ON BOTH HANDS"
                    : "RIGHT HAND PENDING  ·  LEFT HAND SAVED";
                if (compareNote.text != text)
                {
                    compareNote.text = text;
                }

                SetShown(compareNote, text.Length > 0);
            });

            VisualElement actions = El(plate, "ih-actions");
            Label revert = Btn(actions, "REVERT", () => _setup.RevertCurrent(), "ih-btn--wide", "ih-hue-revert");
            // SAVE ITEM saves the item; SAVE POSE only the pose shown (the preset, or the item's own in this hold), as Ctrl+S does.
            Label save = Btn(actions, "SAVE", () => _setup.Saving.SaveCurrent(), "ih-btn--wide", "ih-btn--primary");
            Label all = Btn(actions, "SAVE ALL", () => _setup.SaveAll(), "ih-btn--wide");
            Label status = Txt(plate, string.Empty, "ih-status");
            _refreshers.Add(() =>
            {
                bool grip = _setup.Tab == ViewerHoldTab.Grip;
                bool dirty = _setup.Saving.CurrentDirty;
                bool seat = _setup.Tab == ViewerHoldTab.Objects;
                revert.text = grip ? "REVERT ITEM" : seat ? "REVERT SEAT" : "REVERT POSE";
                save.text = grip ? "SAVE ITEM" : seat ? "SAVE SEAT" : "SAVE POSE";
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
