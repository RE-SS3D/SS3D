using System;
using SS3D.Systems.Computers;
using SS3D.Systems.Inputs;
using SS3D.UI.MachineInterface.WardTakahashi;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers
{
    /// <summary>
    /// The pieces pages are made of (ui-bible, gameplay/pda-os). An app builds its page from these and looks right in every
    /// theme; it sets no colours or sizes of its own.
    /// </summary>
    public static class ComputerParts
    {
        /// <summary>Words, written in letter by letter when their page opens. Never read as markup: players type some of them.</summary>
        public static Label Text(string text, params string[] classNames)
        {
            Label label = WtParts.Text(text, classNames);
            label.enableRichText = false;
            label.AddToClassList(WtParts.LineClass);
            return label;
        }

        /// <summary>Words that change with the time: <paramref name="now"/> is asked for them a few times a second.</summary>
        public static Label Clock(Func<string> now, params string[] classNames)
        {
            Label clock = Text(now(), classNames);
            clock.schedule.Execute(() => clock.text = now()).Every(200);
            return clock;
        }

        /// <summary>"7:24", a started second counting as one.</summary>
        public static string Minutes(float seconds) => $"{Mathf.CeilToInt(seconds) / 60}:{Mathf.CeilToInt(seconds) % 60:00}";

        public static VisualElement Box(params string[] classNames) => WtParts.Box(classNames);

        /// <summary>The class that fills an element with one of <see cref="ComputerLightColours"/>, or with the unlit grey.</summary>
        public static string LampClass(int? colour) =>
            "pda-lamp--" + (colour is { } lit ? ComputerLightColours.All[lit].Name.ToLowerInvariant() : "off");

        /// <summary>One of the icons named in ComputerIcons.uss, in the theme's colour.</summary>
        public static VisualElement Icon(string name, params string[] classNames)
        {
            VisualElement icon = Box(classNames);
            icon.pickingMode = PickingMode.Ignore;
            icon.AddToClassList("pda-icon");
            icon.AddToClassList("pda-icon--" + name);
            icon.AddToClassList(WtParts.LineClass);
            return icon;
        }

        /// <summary>An app's icon, or any other white picture, in the theme's colour.</summary>
        public static VisualElement Icon(Texture2D picture, params string[] classNames)
        {
            VisualElement icon = Box(classNames);
            icon.pickingMode = PickingMode.Ignore;
            icon.AddToClassList("pda-icon");
            icon.AddToClassList(WtParts.LineClass);
            icon.style.backgroundImage = picture;
            return icon;
        }

        /// <summary>A line across the screen that takes a tap.</summary>
        public static VisualElement Row(string icon, string text, string now, Action tapped) =>
            Row(Icon(icon, "pda-row__icon"), Text(text, "pda-row__name"), now, tapped);

        /// <summary>A line that takes a tap, with an app's icon and something smaller under its name.</summary>
        public static VisualElement Row(Texture2D icon, string text, string under, string now, Action tapped) =>
            Row(Icon(icon, "pda-row__icon"), Two(text, Text(under, "pda-row__sub")), now, tapped);

        /// <summary>The same with one of the named icons.</summary>
        public static VisualElement Row(string icon, string text, string under, string now, Action tapped) =>
            Row(Icon(icon, "pda-row__icon"), Two(text, Text(under, "pda-row__sub")), now, tapped);

        /// <summary>A line that takes a tap, made of <paramref name="words"/>, with what it is now after them.</summary>
        public static VisualElement Row(VisualElement icon, VisualElement words, string now, Action tapped)
        {
            ComputerTap row = new(tapped, "pda-row");
            row.Add(icon);
            row.Add(words);
            if (!string.IsNullOrEmpty(now))
            {
                row.Add(Text(now, "pda-row__now"));
            }

            row.Add(Icon("chevron", "pda-row__more"));
            return row;
        }

        /// <summary>A name with something under it, for the middle of a line.</summary>
        public static VisualElement Two(string text, VisualElement under)
        {
            VisualElement two = Box("pda-row__two");
            two.Add(Text(text, "pda-row__line"));
            two.Add(under);
            return two;
        }

        /// <summary>A bar filled this far, from 0 to 1.</summary>
        public static VisualElement Gauge(float share)
        {
            VisualElement gauge = Box("pda-gauge", WtParts.LineClass);
            VisualElement fill = Box("pda-gauge__fill");
            fill.style.width = Length.Percent(100f * Mathf.Clamp01(share));
            gauge.Add(fill);
            return gauge;
        }

        /// <summary>A line that tells how much of something there is, with a bar.</summary>
        public static VisualElement Measured(string name, string value, float share)
        {
            VisualElement fact = Box("pda-fact");
            fact.Add(Text(name, "pda-fact__name", "pda-fact__name--long"));
            fact.Add(Gauge(share));
            fact.Add(Text(value, "pda-fact__figure"));
            return fact;
        }

        /// <summary>One sentence in the middle of a page that has nothing else to show.</summary>
        public static VisualElement Prompt(string text)
        {
            VisualElement prompt = Box("pda-prompt");
            prompt.Add(Text(text));
            return prompt;
        }

        /// <summary>A line that does something for good: the first tap asks with <paramref name="question"/>.</summary>
        public static VisualElement AskingRow(string icon, string text, string question, Action sure)
        {
            ComputerTap row = new(sure, "pda-row");
            Label name = Text(text, "pda-row__name");
            row.Add(Icon(icon, "pda-row__icon"));
            row.Add(name);
            return row.AskFirst(name, question);
        }

        /// <summary>A line to tick, or one of several to pick from.</summary>
        public static VisualElement Choice(string text, bool on, bool oneOfMany, Action tapped, VisualElement picture = null)
        {
            ComputerTap row = new(tapped, "pda-row");
            row.EnableInClassList("is-on", on);
            VisualElement tick = Box("pda-tick", WtParts.LineClass);
            tick.EnableInClassList("pda-tick--one", oneOfMany);
            tick.Add(Box("pda-tick__mark"));
            row.Add(tick);
            row.Add(Text(text, "pda-row__name"));
            if (picture != null)
            {
                row.Add(picture);
            }

            return row;
        }

        /// <summary>The name of a group of lines.</summary>
        public static VisualElement Head(string text)
        {
            VisualElement head = Box("pda-head");
            head.Add(Text(text));
            return head;
        }

        /// <summary>A line that only tells: a name and what it is.</summary>
        public static VisualElement Fact(string name, string value)
        {
            VisualElement fact = Box("pda-fact");
            fact.Add(Text(name, "pda-fact__name"));
            fact.Add(Text(value, "pda-fact__value"));
            return fact;
        }

        /// <summary>Something to type in. While it has the cursor, the keys type instead of moving the player.</summary>
        public static TextField Field(string text, int maxLength, bool manyLines, Action<string> changed)
        {
            TextField field = new() { label = string.Empty, maxLength = maxLength, multiline = manyLines };
            field.SetValueWithoutNotify(text);
            field.AddToClassList("pda-field");
            field.EnableInClassList("pda-field--lines", manyLines);
            InputTextEntryScope typing = new();
            field.RegisterCallback<FocusInEvent>(_ => typing.Enter());
            field.RegisterCallback<FocusOutEvent>(_ => typing.Exit());
            field.RegisterCallback<DetachFromPanelEvent>(_ => typing.Exit());
            field.RegisterValueChangedCallback(evt => changed(evt.newValue));
            return field;
        }

        public static ComputerTap Push(string text, Action tapped)
        {
            ComputerTap push = new(tapped, "pda-push");
            push.Add(Text(text));
            return push;
        }

        /// <summary>A button that does something for good: the first tap asks with <paramref name="question"/>.</summary>
        public static ComputerTap AskingPush(string text, string question, Action sure)
        {
            ComputerTap push = new(sure, "pda-push");
            Label label = Text(text);
            push.Add(label);
            return push.AskFirst(label, question);
        }
    }
}
