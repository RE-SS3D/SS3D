using System.Collections.Generic;
using SS3D.Interactions;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>How the viewer starts an action.</summary>
    internal enum ViewerBasicActionKind
    {
        Punch,
        Shove,
        /// <summary>An interaction's one-shot toward a spot: a pickup, a put-down, a press, a door.</summary>
        Interact,
        /// <summary>A held loop (kneel, wall work): it cycles for as long as it is held.</summary>
        Hold,
        /// <summary>The point gesture, posed in code: no take and no keys.</summary>
        Point,
        /// <summary>Drinking the held item: a clip with no captured take, made from the item's carry hold.</summary>
        Drink,
        /// <summary>Opening the held can with the other hand, made the same way (<see cref="ViewerOpenClip"/>).</summary>
        Open,
    }

    /// <summary>What stands in front of the body for an action.</summary>
    internal enum ViewerActionProp
    {
        /// <summary>A person, who takes a hit or is pointed at.</summary>
        Person,
        /// <summary>An item on a small table, into the hand.</summary>
        TableItem,
        /// <summary>An item on the floor, into the hand.</summary>
        FloorItem,
        /// <summary>The item in the hand, onto the floor.</summary>
        SetDown,
        Switch,
        Door,
        Wall,
        Tile,
        /// <summary>The item in the hand, which the action uses where it is.</summary>
        HeldItem,
    }

    /// <summary>
    /// One of the Actions mode's generic actions (nothing that belongs to one item or piece of furniture): its name, how it is
    /// started, the take and clip it plays, and what it works.
    /// </summary>
    internal sealed class ViewerBasicAction
    {
        private ViewerBasicAction()
        {
        }

        /// <summary>The browser's heading it sits under.</summary>
        internal string Group { get; private set; }

        internal string Label { get; private set; }

        internal string Detail { get; private set; }

        /// <summary>The action's colour in the panels (a hue class of the stylesheet).</summary>
        internal string Hue { get; private set; }

        internal ViewerBasicActionKind Kind { get; private set; }

        internal ViewerActionProp Prop { get; private set; }

        /// <summary>The take's name in the body's library (<see cref="HumanoidActionLibrary"/>); a name it lacks for the point.</summary>
        internal string ActionName { get; private set; }

        /// <summary>The name of its action clip in the library: the take's, or the interaction's own (the shove's).</summary>
        internal string ClipName { get; private set; }

        /// <summary>The gesture an interaction declares for it, when it is one.</summary>
        internal InteractionClip Gesture { get; private set; }

        /// <summary>The interaction clip the game picks for it (<see cref="InteractionAnimation"/>), or none.</summary>
        internal int Interaction { get; private set; } = InteractionAnimation.None;

        /// <summary>The spot it works, metres above the feet.</summary>
        internal float Height { get; private set; }

        /// <summary>How far in front of the body that spot starts, metres.</summary>
        internal float Distance { get; private set; }

        internal bool OnPerson => Prop == ViewerActionProp.Person;

        /// <summary>Its clip is made from the held item's hold, there being no take to convert (a drink, opening a can).</summary>
        internal bool MadeFromHold => Kind is ViewerBasicActionKind.Drink or ViewerBasicActionKind.Open;

        /// <summary>The items that play its clip, when it is one of theirs (<see cref="MadeFromHold"/>); else null.</summary>
        internal List<GameObject> Items { get; private set; }

        /// <summary>Its clip is one item's own.</summary>
        internal bool OwnClip { get; private set; }

        /// <summary>An item can leave this clip for one of its own.</summary>
        internal bool CanSplit { get; private set; }

        /// <summary>It moves or uses an item, which the browser lets the tester pick.</summary>
        internal bool TakesItem => Prop is ViewerActionProp.TableItem or ViewerActionProp.FloorItem or ViewerActionProp.SetDown
            or ViewerActionProp.HeldItem;

        internal static List<ViewerBasicAction> All() => new()
        {
            new()
            {
                Group = "HANDS", Label = "PUNCH", Detail = "HARM, EMPTY HAND", Hue = "ih-hue-punch", Kind = ViewerBasicActionKind.Punch,
                Prop = ViewerActionProp.Person, ActionName = MeleeSwingAnimation.Punch.StateName,
                ClipName = MeleeSwingAnimation.Punch.StateName, Distance = 0.6f,
            },
            Of("HANDS", "SHOVE", "OPEN HAND", "ih-hue-shove", ViewerBasicActionKind.Shove, ViewerActionProp.Person, InteractionClip.Shove, 1.2f, 0.6f),
            Of("HANDS", "HUG", "BOTH ARMS", "ih-hue-pickup", ViewerBasicActionKind.Interact, ViewerActionProp.Person, InteractionClip.Hug, 1.1f, 0.7f),
            Of("HANDS", "PAT", "ON THE HEAD", "ih-hue-pickup", ViewerBasicActionKind.Interact, ViewerActionProp.Person, InteractionClip.PatHead, 1.33f, 0.7f),
            new()
            {
                Group = "HANDS", Label = "POINT", Detail = "AT A PERSON", Hue = "ih-hue-point", Kind = ViewerBasicActionKind.Point,
                Prop = ViewerActionProp.Person, ActionName = "Point", ClipName = "Point", Distance = 2f,
            },
            Of("REACH", "PICKUP", "OFF A TABLE", "ih-hue-pickup", ViewerBasicActionKind.Interact, ViewerActionProp.TableItem, InteractionClip.PickUp,
                0.85f, 0.6f),
            Of("REACH", "FLOOR PICKUP", "BEND FOR IT", "ih-hue-pickup", ViewerBasicActionKind.Interact, ViewerActionProp.FloorItem,
                InteractionClip.PickUp, 0.05f, 0.45f),
            Of("REACH", "PUT DOWN", "ON THE FLOOR", "ih-hue-pickup", ViewerBasicActionKind.Interact, ViewerActionProp.SetDown, InteractionClip.PutDown,
                0.05f, 0.45f),
            Of("REACH", "PRESS", "BUTTON, SWITCH", "ih-hue-keys", ViewerBasicActionKind.Interact, ViewerActionProp.Switch,
                InteractionClip.LightSwitch, 1.2f, 0.55f),
            Of("REACH", "DOOR", "AIRLOCK", "ih-hue-stance", ViewerBasicActionKind.Interact, ViewerActionProp.Door, InteractionClip.Reach, 1.1f,
                0.6f),
            Of("WORK", "KNEEL", "HELD, AT THE FLOOR", "ih-hue-timing", ViewerBasicActionKind.Hold, ViewerActionProp.Tile,
                InteractionClip.Kneel, 0.05f, 0.5f),
            Of("WORK", "WALL WORK", "HELD, AT A WALL", "ih-hue-curve", ViewerBasicActionKind.Hold, ViewerActionProp.Wall,
                InteractionClip.WallWork, 1.2f, 0.55f),
        };

        /// <summary>
        /// A drink or a can opening with the clip <paramref name="clipName"/>, its items to be added
        /// (<see cref="ViewerItemClips.Entries"/>).
        /// </summary>
        internal static ViewerBasicAction OfItem(ViewerBasicActionKind kind, string clipName, string detail, bool own, bool canSplit)
        {
            bool open = kind == ViewerBasicActionKind.Open;
            ViewerBasicAction action = Of("ITEM", open ? "OPEN" : "DRINK", detail, open ? "ih-hue-keys" : "ih-hue-stance", kind,
                ViewerActionProp.HeldItem, open ? InteractionClip.OpenCan : InteractionClip.Drink, 1.1f, 0.6f);
            action.ClipName = clipName;
            action.Items = new List<GameObject>();
            action.OwnClip = own;
            action.CanSplit = canSplit;
            return action;
        }

        /// <summary>An interaction's action: the take and clip the game plays for <paramref name="gesture"/> at that height.</summary>
        private static ViewerBasicAction Of(string group, string label, string detail, string hue, ViewerBasicActionKind kind,
            ViewerActionProp prop, InteractionClip gesture, float height, float distance)
        {
            int clip = InteractionAnimation.ChooseClip(gesture, height);
            string take = InteractionAnimation.TryGetClip(clip, out InteractionAnimation.Clip entry) ? entry.StateName : string.Empty;
            return new ViewerBasicAction
            {
                Group = group, Label = label, Detail = detail, Hue = hue, Kind = kind, Prop = prop, Gesture = gesture,
                Interaction = clip, ActionName = take, ClipName = InteractionAnimation.ActionName(clip), Height = height,
                Distance = distance,
            };
        }
    }
}
