using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;

namespace SS3D.Data.Persistence
{
    /// <summary>What the map editor's Settings panel shows for one field.</summary>
    public enum SetupFieldKind : byte
    {
        Toggle = 0,
        Number = 1,
        Choice = 2,
    }

    /// <summary>One <see cref="SetupFieldAttribute"/> field of a setup object, read for the Settings panel.</summary>
    public struct SetupFieldInfo
    {
        public string Field;
        public string Label;
        public SetupFieldKind Kind;

        /// <summary>Invariant text: "true"/"false", a number, or a choice's numeric value.</summary>
        public string Value;

        public float Min;
        public float Max;
        public float Step;
        public string Unit;

        /// <summary>A choice field's names, in value order; <see cref="ChoiceValues"/> holds what each one stores.</summary>
        public string[] Choices;

        public string[] ChoiceValues;
    }

    /// <summary>
    /// Reads a setup object's <see cref="SetupFieldAttribute"/> fields for the Settings panel and writes one back from the
    /// panel's text, clamped to the attribute's range. Pure, so it runs the same in EditMode tests.
    /// </summary>
    public static class SetupFields
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public;

        public static List<SetupFieldInfo> Describe(object setup)
        {
            var fields = new List<SetupFieldInfo>();
            if (setup == null)
                return fields;

            foreach (FieldInfo field in BaseFirst(setup.GetType()))
            {
                SetupFieldAttribute attribute = field.GetCustomAttribute<SetupFieldAttribute>();
                if (attribute == null || !TryKind(field.FieldType, attribute, out SetupFieldKind kind))
                    continue;

                var info = new SetupFieldInfo
                {
                    Field = field.Name,
                    Label = attribute.Label,
                    Kind = kind,
                    Value = Format(field.GetValue(setup)),
                    Min = attribute.Min,
                    Max = attribute.Max,
                    Step = attribute.Step,
                    Unit = attribute.Unit ?? string.Empty,
                    Choices = Array.Empty<string>(),
                    ChoiceValues = Array.Empty<string>(),
                };

                if (kind == SetupFieldKind.Choice)
                {
                    Array values = Enum.GetValues(attribute.Choices);
                    info.Choices = new string[values.Length];
                    info.ChoiceValues = new string[values.Length];
                    for (int i = 0; i < values.Length; i++)
                    {
                        object value = values.GetValue(i);
                        info.Choices[i] = Enum.GetName(attribute.Choices, value);
                        info.ChoiceValues[i] = Format(Convert.ChangeType(value, Enum.GetUnderlyingType(attribute.Choices), CultureInfo.InvariantCulture));
                    }
                }

                fields.Add(info);
            }

            return fields;
        }

        /// <summary>
        /// Sets <paramref name="fieldName"/> on <paramref name="setup"/> from the panel's text. False, leaving the object
        /// unchanged, for a field without the attribute, text that doesn't parse, or a choice the enum doesn't have.
        /// </summary>
        public static bool TrySet(object setup, string fieldName, string text)
        {
            if (setup == null || string.IsNullOrEmpty(fieldName) || text == null)
                return false;

            FieldInfo field = setup.GetType().GetField(fieldName, Instance);
            SetupFieldAttribute attribute = field?.GetCustomAttribute<SetupFieldAttribute>();
            if (attribute == null || !TryKind(field.FieldType, attribute, out SetupFieldKind kind))
                return false;

            if (kind == SetupFieldKind.Toggle)
            {
                if (!bool.TryParse(text, out bool on))
                    return false;

                field.SetValue(setup, on);
                return true;
            }

            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                || double.IsNaN(number) || double.IsInfinity(number))
                return false;

            if (kind == SetupFieldKind.Choice)
            {
                object choice = Convert.ChangeType(Math.Round(number), Enum.GetUnderlyingType(attribute.Choices), CultureInfo.InvariantCulture);
                if (!Enum.IsDefined(attribute.Choices, choice))
                    return false;

                field.SetValue(setup, Convert.ChangeType(choice, field.FieldType, CultureInfo.InvariantCulture));
                return true;
            }

            number = Math.Clamp(number, attribute.Min, attribute.Max);
            if (field.FieldType == typeof(float))
                field.SetValue(setup, (float)number);
            else
                field.SetValue(setup, (int)Math.Clamp(Math.Round(number), int.MinValue, int.MaxValue));

            return true;
        }

        /// <summary>A base class's fields before a subclass's (reflection lists them the other way), so "On" leads.</summary>
        private static IEnumerable<FieldInfo> BaseFirst(Type type)
        {
            var chain = new List<Type>();
            for (Type current = type; current != null && current != typeof(object); current = current.BaseType)
                chain.Add(current);

            for (int i = chain.Count - 1; i >= 0; i--)
            {
                foreach (FieldInfo field in chain[i].GetFields(Instance | BindingFlags.DeclaredOnly))
                    yield return field;
            }
        }

        private static bool TryKind(Type type, SetupFieldAttribute attribute, out SetupFieldKind kind)
        {
            kind = SetupFieldKind.Number;
            if (attribute.Choices != null)
            {
                kind = SetupFieldKind.Choice;
                return attribute.Choices.IsEnum && (type == typeof(byte) || type == typeof(int));
            }

            if (type == typeof(bool))
            {
                kind = SetupFieldKind.Toggle;
                return true;
            }

            return type == typeof(int) || type == typeof(float);
        }

        private static string Format(object value) => value switch
        {
            bool on => on ? "true" : "false",
            float number => number.ToString("R", CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value?.ToString() ?? string.Empty,
        };
    }
}
