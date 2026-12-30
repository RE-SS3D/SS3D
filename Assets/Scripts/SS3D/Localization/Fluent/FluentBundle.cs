using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SS3D.Localization.Fluent
{
    public sealed class FluentBundle
    {
        private readonly Dictionary<string, FluentMessage> _messages = new();
        private readonly Dictionary<string, FluentMessage> _terms = new();

        public FluentBundle(string locale)
        {
            Locale = string.IsNullOrEmpty(locale) ? "en" : locale;
        }

        public string Locale { get; }

        public IEnumerable<string> MessageIds => _messages.Keys;

        public void AddResource(string source)
        {
            Dictionary<string, FluentMessage> messages = FluentParser.ParseResource(source, out Dictionary<string, FluentMessage> terms);
            foreach (KeyValuePair<string, FluentMessage> pair in messages)
            {
                _messages[pair.Key] = pair.Value;
            }

            foreach (KeyValuePair<string, FluentMessage> pair in terms)
            {
                _terms[pair.Key] = pair.Value;
            }
        }

        public bool HasMessage(string id) => _messages.ContainsKey(id);

        public string FormatMessage(string id, IReadOnlyDictionary<string, object> arguments = null)
        {
            if (!_messages.TryGetValue(id, out FluentMessage message))
            {
                return null;
            }

            if (message.Value == null)
            {
                return string.Empty;
            }

            return Evaluate(message.Value, arguments, new HashSet<string> { id });
        }

        public string FormatAttribute(string id, string attribute, IReadOnlyDictionary<string, object> arguments = null)
        {
            if (!_messages.TryGetValue(id, out FluentMessage message)
                || !message.Attributes.TryGetValue(attribute, out List<PatternNode> pattern))
            {
                return null;
            }

            return Evaluate(pattern, arguments, new HashSet<string> { id });
        }

        private string Evaluate(List<PatternNode> pattern, IReadOnlyDictionary<string, object> arguments, HashSet<string> stack)
        {
            StringBuilder builder = new();
            foreach (PatternNode node in pattern)
            {
                if (node is TextNode text)
                {
                    builder.Append(text.Text);
                    continue;
                }

                object value = EvaluateExpression(((ExpressionNode)node).Expression, arguments, stack);
                builder.Append(FormatValue(value));
            }

            return builder.ToString();
        }

        private object EvaluateExpression(FluentExpression expression, IReadOnlyDictionary<string, object> arguments, HashSet<string> stack)
        {
            switch (expression)
            {
                case VariableExpression variable:
                    if (arguments == null || !arguments.TryGetValue(variable.Name, out object argument) || argument == null)
                    {
                        return string.Empty;
                    }

                    return NormalizeArgument(argument);
                case StringLiteralExpression literal:
                    return literal.Value;
                case NumberLiteralExpression number:
                    return new FluentNumber(number.Value);
                case MessageReferenceExpression reference:
                    return EvaluateReference(_messages, reference.Id, reference.Attribute, arguments, stack);
                case TermReferenceExpression term:
                    return EvaluateReference(_terms, term.Id, term.Attribute, arguments, stack);
                case FunctionCallExpression function:
                    return EvaluateFunction(function, arguments, stack);
                case SelectExpression select:
                    return EvaluateSelect(select, arguments, stack);
                default:
                    return string.Empty;
            }
        }

        private object EvaluateReference(
            Dictionary<string, FluentMessage> source,
            string id,
            string attribute,
            IReadOnlyDictionary<string, object> arguments,
            HashSet<string> stack)
        {
            if (!source.TryGetValue(id, out FluentMessage message))
            {
                return string.Empty;
            }

            List<PatternNode> pattern = attribute != null
                ? (message.Attributes.TryGetValue(attribute, out List<PatternNode> attributePattern) ? attributePattern : null)
                : message.Value;
            if (pattern == null)
            {
                return string.Empty;
            }

            string guard = attribute == null ? id : id + "." + attribute;
            if (!stack.Add(guard))
            {
                return string.Empty;
            }

            try
            {
                return Evaluate(pattern, arguments, stack);
            }
            finally
            {
                stack.Remove(guard);
            }
        }

        private object EvaluateFunction(FunctionCallExpression function, IReadOnlyDictionary<string, object> arguments, HashSet<string> stack)
        {
            string name = function.Name.ToUpperInvariant();
            if (name != "NUMBER" || function.Arguments.Count == 0)
            {
                return string.Empty;
            }

            object first = EvaluateExpression(function.Arguments[0].Expression, arguments, stack);
            double value = first is FluentNumber number
                ? number.Value
                : double.TryParse(Convert.ToString(first, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
                    ? parsed
                    : 0d;
            FluentNumberOptions options = null;
            for (int i = 1; i < function.Arguments.Count; i++)
            {
                FunctionCallArgument argument = function.Arguments[i];
                if (argument.Name == null)
                {
                    continue;
                }

                object optionValue = EvaluateExpression(argument.Expression, arguments, stack);
                options ??= new FluentNumberOptions();
                switch (argument.Name)
                {
                    case "minimumFractionDigits":
                        options.MinimumFractionDigits = (int)ToDouble(optionValue);
                        break;
                    case "maximumFractionDigits":
                        options.MaximumFractionDigits = (int)ToDouble(optionValue);
                        break;
                    case "useGrouping":
                        options.UseGrouping = optionValue is bool flag ? flag : string.Equals(Convert.ToString(optionValue, CultureInfo.InvariantCulture), "true", StringComparison.OrdinalIgnoreCase);
                        break;
                }
            }

            return FluentNumberFormatter.Format(value, Locale, options);
        }

        private object EvaluateSelect(SelectExpression select, IReadOnlyDictionary<string, object> arguments, HashSet<string> stack)
        {
            object selector = EvaluateExpression(select.Selector, arguments, stack);
            SelectVariant selected = null;
            SelectVariant fallback = null;

            if (selector is FluentNumber number)
            {
                string exact = Math.Abs(number.Value - Math.Round(number.Value)) < 1e-9
                    ? ((long)Math.Round(number.Value)).ToString(CultureInfo.InvariantCulture)
                    : number.Value.ToString(CultureInfo.InvariantCulture);
                string category = FluentPluralRules.Select(Locale, number.Value);
                SelectVariant categoryMatch = null;
                foreach (SelectVariant variant in select.Variants)
                {
                    if (variant.IsDefault)
                    {
                        fallback = variant;
                    }

                    if (variant.Key == exact)
                    {
                        selected = variant;
                        break;
                    }

                    if (categoryMatch == null && variant.Key == category)
                    {
                        categoryMatch = variant;
                    }
                }

                selected ??= categoryMatch;
            }
            else
            {
                string key = selector is bool boolean
                    ? (boolean ? "true" : "false")
                    : Convert.ToString(selector, CultureInfo.InvariantCulture);
                foreach (SelectVariant variant in select.Variants)
                {
                    if (variant.IsDefault)
                    {
                        fallback = variant;
                    }

                    if (!variant.IsDefault && variant.Key == key)
                    {
                        selected = variant;
                        break;
                    }
                }
            }

            selected ??= fallback ?? (select.Variants.Count > 0 ? select.Variants[0] : null);
            return selected == null ? string.Empty : Evaluate(selected.Pattern, arguments, stack);
        }

        private static object NormalizeArgument(object value)
        {
            switch (value)
            {
                case FluentNumber _:
                case bool _:
                case string _:
                    return value;
                case double number:
                    return new FluentNumber(number);
                case float number:
                    return new FluentNumber(number);
                case decimal number:
                    return new FluentNumber((double)number);
                case int number:
                    return new FluentNumber(number);
                case long number:
                    return new FluentNumber(number);
                case short number:
                    return new FluentNumber(number);
                case byte number:
                    return new FluentNumber(number);
                default:
                    return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
            }
        }

        private string FormatValue(object value)
        {
            switch (value)
            {
                case null:
                    return string.Empty;
                case FluentNumber number:
                    return FluentNumberFormatter.Format(number.Value, Locale, number.Options ?? new FluentNumberOptions { UseGrouping = false });
                case bool boolean:
                    return boolean ? "true" : "false";
                case string text:
                    return text;
                default:
                    return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
            }
        }

        private static double ToDouble(object value)
        {
            if (value is FluentNumber number)
            {
                return number.Value;
            }

            return double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out double result)
                ? result
                : 0d;
        }
    }
}
