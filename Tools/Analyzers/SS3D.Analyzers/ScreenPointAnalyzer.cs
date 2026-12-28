using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SS3D.Analyzers
{
    /// <summary>
    /// SS3D0018: runtime code turns a world point into a screen or panel point only through ScreenProjector, which is handed
    /// out once the frame's bodies and camera have moved. Read earlier, the point is a step behind and the UI shakes.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class ScreenPointAnalyzer : DiagnosticAnalyzer
    {
        private const string Projector = "SS3D.Systems.Inputs.ScreenProjector";

        private static readonly ImmutableHashSet<string> Projections = ImmutableHashSet.Create(
            "UnityEngine.Camera.WorldToScreenPoint",
            "UnityEngine.RectTransformUtility.WorldToScreenPoint",
            "UnityEngine.UIElements.RuntimePanelUtils.CameraTransformWorldToPanel",
            "UnityEngine.UIElements.RuntimePanelUtils.CameraTransformWorldToPanelRect");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(Descriptors.ScreenPoint);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            // The name rather than the call, so handing the method on as a delegate counts too.
            context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.IdentifierName);
        }

        private static void Analyze(SyntaxNodeAnalysisContext context)
        {
            string name = ((IdentifierNameSyntax)context.Node).Identifier.ValueText;
            if ((name != "WorldToScreenPoint" && !name.StartsWith("CameraTransformWorldToPanel", System.StringComparison.Ordinal))
                || !Scope.IsRuntime(context.Compilation, context.Node.SyntaxTree))
            {
                return;
            }

            SymbolInfo info = context.SemanticModel.GetSymbolInfo(context.Node, context.CancellationToken);
            if (info.Symbol is not IMethodSymbol method
                || !Projections.Contains(method.ContainingType.ToDisplayString() + "." + method.Name)
                || context.ContainingSymbol?.ContainingType?.ToDisplayString() == Projector)
            {
                return;
            }

            context.ReportDiagnostic(Diagnostic.Create(
                Descriptors.ScreenPoint, context.Node.GetLocation(), method.ContainingType.Name + "." + method.Name));
        }
    }
}
