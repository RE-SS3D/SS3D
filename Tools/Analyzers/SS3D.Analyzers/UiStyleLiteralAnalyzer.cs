using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace SS3D.Analyzers
{
    /// <summary>
    /// SS3D0014: colours and font sizes come from the UI's USS tokens, not from C# (TECH_DEBT §1.45, contributor-scale debt
    /// N1). In SS3D runtime code it flags a write to an inline style's colour or font size (<c>style.color</c>,
    /// <c>backgroundColor</c>, the border colours, <c>unityBackgroundImageTintColor</c>, <c>unityTextOutlineColor</c>,
    /// <c>fontSize</c>), except a reset to a <c>StyleKeyword</c>; and in UI code (a file under a <c>UI</c> folder) any
    /// <c>new Color(…)</c> or <c>new Color32(…)</c>. Toggle a USS class instead. Existing files are grandfathered, and the
    /// Growth check keeps their counts from rising.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class UiStyleLiteralAnalyzer : DiagnosticAnalyzer
    {
        private static readonly ImmutableHashSet<string> StyleMembers = ImmutableHashSet.Create(
            "color", "backgroundColor", "borderColor", "borderLeftColor", "borderRightColor", "borderTopColor", "borderBottomColor",
            "unityBackgroundImageTintColor", "unityTextOutlineColor", "fontSize");

        private static readonly SymbolDisplayFormat FullName = new(
            typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces);

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Descriptors.UiStyleLiteral);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterOperationAction(AnalyzeAssignment, OperationKind.SimpleAssignment);
            context.RegisterOperationAction(AnalyzeCreation, OperationKind.ObjectCreation);
        }

        private static void AnalyzeAssignment(OperationAnalysisContext context)
        {
            var assignment = (ISimpleAssignmentOperation)context.Operation;
            if (assignment.Target is not IPropertyReferenceOperation property || !StyleMembers.Contains(property.Property.Name)
                || property.Property.ContainingType?.ToDisplayString(FullName) != "UnityEngine.UIElements.IStyle"
                || !Scope.IsRuntime(context.Compilation, context.Operation.Syntax.SyntaxTree)
                || IsKeyword(assignment.Value))
            {
                return;
            }

            context.ReportDiagnostic(Diagnostic.Create(Descriptors.UiStyleLiteral, context.Operation.Syntax.GetLocation(), "style." + property.Property.Name));
        }

        private static void AnalyzeCreation(OperationAnalysisContext context)
        {
            var creation = (IObjectCreationOperation)context.Operation;
            string type = creation.Type?.ToDisplayString(FullName);
            if (type is not ("UnityEngine.Color" or "UnityEngine.Color32") || !IsUiCode(context))
            {
                return;
            }

            context.ReportDiagnostic(Diagnostic.Create(Descriptors.UiStyleLiteral, context.Operation.Syntax.GetLocation(), "new " + creation.Type.Name + "(…)"));
        }

        /// <summary>A reset (<c>style.color = StyleKeyword.Null</c>) hands the property back to the USS.</summary>
        private static bool IsKeyword(IOperation value)
        {
            while (value is IConversionOperation conversion)
            {
                value = conversion.Operand;
            }

            if (value is IObjectCreationOperation creation && creation.Arguments.Length == 1)
            {
                value = creation.Arguments[0].Value;
                while (value is IConversionOperation inner)
                {
                    value = inner.Operand;
                }
            }

            return value?.Type?.ToDisplayString(FullName) == "UnityEngine.UIElements.StyleKeyword";
        }

        private static bool IsUiCode(OperationAnalysisContext context)
        {
            string path = (context.Operation.Syntax.SyntaxTree.FilePath ?? string.Empty).Replace('\\', '/');
            return Scope.IsRuntime(context.Compilation, context.Operation.Syntax.SyntaxTree)
                && path.IndexOf("/UI/", StringComparison.Ordinal) >= 0;
        }
    }
}
