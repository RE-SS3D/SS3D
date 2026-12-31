using System.Collections.Generic;

namespace SS3D.Localization.Fluent
{
    internal abstract class PatternNode
    {
    }

    internal sealed class TextNode : PatternNode
    {
        public TextNode(string text)
        {
            Text = text;
        }

        public string Text { get; }
    }

    internal sealed class ExpressionNode : PatternNode
    {
        public ExpressionNode(FluentExpression expression)
        {
            Expression = expression;
        }

        public FluentExpression Expression { get; }
    }

    internal abstract class FluentExpression
    {
    }

    internal sealed class VariableExpression : FluentExpression
    {
        public VariableExpression(string name)
        {
            Name = name;
        }

        public string Name { get; }
    }

    internal sealed class StringLiteralExpression : FluentExpression
    {
        public StringLiteralExpression(string value)
        {
            Value = value;
        }

        public string Value { get; }
    }

    internal sealed class NumberLiteralExpression : FluentExpression
    {
        public NumberLiteralExpression(double value)
        {
            Value = value;
        }

        public double Value { get; }
    }

    internal sealed class MessageReferenceExpression : FluentExpression
    {
        public MessageReferenceExpression(string id, string attribute)
        {
            Id = id;
            Attribute = attribute;
        }

        public string Id { get; }

        public string Attribute { get; }
    }

    internal sealed class TermReferenceExpression : FluentExpression
    {
        public TermReferenceExpression(string id, string attribute)
        {
            Id = id;
            Attribute = attribute;
        }

        public string Id { get; }

        public string Attribute { get; }
    }

    internal sealed class FunctionCallArgument
    {
        public FunctionCallArgument(string name, FluentExpression expression)
        {
            Name = name;
            Expression = expression;
        }

        public string Name { get; }

        public FluentExpression Expression { get; }
    }

    internal sealed class FunctionCallExpression : FluentExpression
    {
        public FunctionCallExpression(string name, List<FunctionCallArgument> arguments)
        {
            Name = name;
            Arguments = arguments;
        }

        public string Name { get; }

        public List<FunctionCallArgument> Arguments { get; }
    }

    internal sealed class SelectVariant
    {
        public SelectVariant(string key, bool isDefault, List<PatternNode> pattern)
        {
            Key = key;
            IsDefault = isDefault;
            Pattern = pattern;
        }

        public string Key { get; }

        public bool IsDefault { get; }

        public List<PatternNode> Pattern { get; }
    }

    internal sealed class SelectExpression : FluentExpression
    {
        public SelectExpression(FluentExpression selector, List<SelectVariant> variants)
        {
            Selector = selector;
            Variants = variants;
        }

        public FluentExpression Selector { get; }

        public List<SelectVariant> Variants { get; }
    }

    internal sealed class FluentMessage
    {
        public FluentMessage(string id)
        {
            Id = id;
        }

        public string Id { get; }

        public List<PatternNode> Value { get; set; }

        public Dictionary<string, List<PatternNode>> Attributes { get; } = new();
    }
}
