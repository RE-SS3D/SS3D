using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SS3D.Analyzers
{
    /// <summary>SS3D0003: no scene-wide object searches in SS3D runtime code.</summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class FindObjectAnalyzer : DiagnosticAnalyzer
    {
        private static readonly ImmutableHashSet<string> ObjectMethods = ImmutableHashSet.Create(
            "FindObjectOfType", "FindObjectsOfType", "FindObjectsByType", "FindFirstObjectByType", "FindAnyObjectByType");

        private static readonly ImmutableHashSet<string> GameObjectMethods = ImmutableHashSet.Create(
            "Find", "FindWithTag", "FindGameObjectWithTag", "FindGameObjectsWithTag");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(Descriptors.FindObject);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterCompilationStartAction(start =>
            {
                INamedTypeSymbol unityObject = start.Compilation.GetTypeByMetadataName("UnityEngine.Object");
                INamedTypeSymbol gameObject = start.Compilation.GetTypeByMetadataName("UnityEngine.GameObject");
                INamedTypeSymbol resources = start.Compilation.GetTypeByMetadataName("UnityEngine.Resources");
                if (unityObject == null)
                {
                    return;
                }

                start.RegisterSyntaxNodeAction(c => Analyze(c, unityObject, gameObject, resources), SyntaxKind.InvocationExpression);
            });
        }

        private static void Analyze(SyntaxNodeAnalysisContext context, INamedTypeSymbol unityObject, INamedTypeSymbol gameObject,
            INamedTypeSymbol resources)
        {
            if (!Scope.IsRuntime(context.Compilation, context.Node.SyntaxTree))
            {
                return;
            }

            var invocation = (InvocationExpressionSyntax)context.Node;
            if (context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol method
                || !method.IsStatic)
            {
                return;
            }

            bool hit = (ObjectMethods.Contains(method.Name) && SymbolEqualityComparer.Default.Equals(method.ContainingType, unityObject))
                || (GameObjectMethods.Contains(method.Name) && SymbolEqualityComparer.Default.Equals(method.ContainingType, gameObject))
                || (method.Name == "FindObjectsOfTypeAll" && SymbolEqualityComparer.Default.Equals(method.ContainingType, resources));
            if (!hit)
            {
                return;
            }

            Location location = invocation.Expression is MemberAccessExpressionSyntax member
                ? member.Name.GetLocation()
                : invocation.Expression.GetLocation();
            context.ReportDiagnostic(Diagnostic.Create(
                Descriptors.FindObject, location, method.ContainingType.Name + "." + method.Name));
        }
    }
}
