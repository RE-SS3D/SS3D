using System.Linq;
using Microsoft.CodeAnalysis;

namespace SS3D.Analyzers
{
    /// <summary>
    /// Whether static state declares its lifetime with <c>[ProcessScoped]</c>, <c>[SessionScoped]</c> or <c>[RoundScoped]</c>
    /// (contributor-scale debt E1). A declared static is reset by <c>SessionScope</c> or reviewed as process-wide, so SS3D0013
    /// and SS3D0015 accept it without a suppression.
    /// </summary>
    internal static class ScopeDeclaration
    {
        private const string Namespace = "SS3D.Attributes";

        private static readonly string[] ScopeAttributes =
        {
            "ProcessScopedAttribute", "SessionScopedAttribute", "RoundScopedAttribute",
        };

        public static bool Declares(ISymbol symbol)
        {
            if (symbol is IFieldSymbol { AssociatedSymbol: { } property })
            {
                symbol = property;
            }

            return symbol.GetAttributes().Any(a => a.AttributeClass is { } type
                && type.ContainingNamespace?.ToDisplayString() == Namespace
                && ScopeAttributes.Contains(type.Name));
        }

        /// <summary>A <c>[SessionReset]</c> method: the reset itself, which clears what the scope owns.</summary>
        public static bool IsSessionReset(ISymbol symbol) =>
            symbol is IMethodSymbol method && method.GetAttributes().Any(a => a.AttributeClass is { } type
                && type.Name == "SessionResetAttribute" && type.ContainingNamespace?.ToDisplayString() == Namespace);
    }
}
