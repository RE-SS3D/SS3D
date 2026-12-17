using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace SS3D.Analyzers
{
    /// <summary>
    /// SS3D0010: reagents go by registry index at runtime (matter model, Decision 60 (3)). A call that hands a reagent's string
    /// id to a <c>string reagentId</c> parameter resolves it by name, so runtime code may make one only inside a member or type
    /// marked <c>[ReagentIdBoundary]</c>: saves, authored data read at load, console commands and the connect handshake.
    /// Passing on the enclosing method's own <c>reagentId</c> parameter is allowed: its callers are checked instead.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class ReagentIdAnalyzer : DiagnosticAnalyzer
    {
        private const string ParameterName = "reagentId";
        private const string BoundaryAttribute = "ReagentIdBoundaryAttribute";

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Descriptors.ReagentId);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterOperationAction(Analyze, OperationKind.Argument);
        }

        private static void Analyze(OperationAnalysisContext context)
        {
            var argument = (IArgumentOperation)context.Operation;
            IParameterSymbol parameter = argument.Parameter;
            if (parameter == null || parameter.Name != ParameterName || parameter.Type.SpecialType != SpecialType.System_String
                || !Scope.IsRuntime(context.Compilation, argument.Syntax.SyntaxTree))
            {
                return;
            }

            if (IsForwarded(argument.Value) || InBoundary(context.ContainingSymbol))
            {
                return;
            }

            ISymbol callee = parameter.ContainingSymbol;
            string name = callee is IMethodSymbol { MethodKind: MethodKind.Constructor } constructor
                ? constructor.ContainingType.Name
                : callee.ContainingType?.Name + "." + callee.Name;
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.ReagentId, argument.Syntax.GetLocation(), name));
        }

        // The enclosing method's own reagentId, passed on unchanged.
        private static bool IsForwarded(IOperation value)
        {
            while (value is IConversionOperation conversion)
            {
                value = conversion.Operand;
            }

            return value is IParameterReferenceOperation reference && reference.Parameter.Name == ParameterName;
        }

        private static bool InBoundary(ISymbol symbol)
        {
            for (; symbol != null; symbol = symbol.ContainingSymbol)
            {
                if (symbol is INamespaceSymbol)
                {
                    return false;
                }

                foreach (AttributeData attribute in symbol.GetAttributes())
                {
                    if (attribute.AttributeClass?.Name == BoundaryAttribute)
                    {
                        return true;
                    }
                }

                // A property or event accessor's attributes sit on the property or event.
                if (symbol is IMethodSymbol { AssociatedSymbol: { } associated } && InBoundary(associated))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
