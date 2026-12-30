using System;
using System.Globalization;

namespace SS3D.Localization.Fluent
{
    public sealed class FluentNumberOptions
    {
        public int? MinimumFractionDigits { get; set; }

        public int? MaximumFractionDigits { get; set; }

        public bool? UseGrouping { get; set; }
    }

    internal sealed class FluentNumber
    {
        public FluentNumber(double value, FluentNumberOptions options = null)
        {
            Value = value;
            Options = options;
        }

        public double Value { get; }

        public FluentNumberOptions Options { get; }
    }

    public static class FluentNumberFormatter
    {
        public static string Format(double value, string locale, FluentNumberOptions options = null)
        {
            CultureInfo culture = ResolveCulture(locale);
            int minimum = Math.Max(0, options?.MinimumFractionDigits ?? 0);
            bool isInteger = Math.Abs(value - Math.Round(value)) < 1e-9;
            int maximum = options?.MaximumFractionDigits ?? (isInteger ? 0 : 3);
            if (maximum < minimum)
            {
                maximum = minimum;
            }

            bool grouping = options?.UseGrouping ?? true;
            string integerPart = grouping ? "#,##0" : "0";
            string pattern = integerPart;
            if (maximum > 0)
            {
                pattern += "." + new string('0', minimum) + new string('#', maximum - minimum);
            }

            return value.ToString(pattern, culture);
        }

        private static CultureInfo ResolveCulture(string locale)
        {
            if (string.IsNullOrEmpty(locale))
            {
                return CultureInfo.InvariantCulture;
            }

            try
            {
                return CultureInfo.GetCultureInfo(locale);
            }
            catch (CultureNotFoundException)
            {
                return CultureInfo.InvariantCulture;
            }
        }
    }

    public static class FluentPluralRules
    {
        public static string Select(string locale, double value)
        {
            string language = (locale ?? string.Empty).Split('-')[0].ToLowerInvariant();
            double absolute = Math.Abs(value);
            bool isInteger = Math.Abs(absolute - Math.Round(absolute)) < 1e-9;
            long integer = (long)Math.Floor(absolute);

            switch (language)
            {
                case "en":
                    return isInteger && integer == 1 ? "one" : "other";
                case "fr":
                case "pt":
                    return isInteger && (integer == 0 || integer == 1) ? "one" : "other";
                case "ru":
                case "uk":
                    if (!isInteger)
                    {
                        return "other";
                    }

                    long mod10 = integer % 10;
                    long mod100 = integer % 100;
                    if (mod10 == 1 && mod100 != 11)
                    {
                        return "one";
                    }

                    if (mod10 >= 2 && mod10 <= 4 && (mod100 < 12 || mod100 > 14))
                    {
                        return "few";
                    }

                    return "many";
                default:
                    return isInteger && integer == 1 ? "one" : "other";
            }
        }
    }
}
