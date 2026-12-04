using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SS3D.Analyzers
{
    /// <summary>
    /// SS3D0006: a humanoid body's replicated state goes through its one tick-stamped timeline (body network state,
    /// Decision 1). Body code (runtime code under <c>Systems/Entities/Humanoid/</c>) declares no SyncVar or SyncObject
    /// (FishNet 3's attributes, or FishNet 4's <c>SyncVar&lt;T&gt;</c> and synced collections) and does not use
    /// <c>NetworkTransform</c> or <c>NetworkAnimator</c>, each of which would be a second channel with its own clock.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class BodyChannelAnalyzer : DiagnosticAnalyzer
    {
        private const string BodyRoot = "Assets/Scripts/SS3D/Systems/Entities/Humanoid/";
        private const string SynchronizingNamespace = "FishNet.Object.Synchronizing";

        private static readonly ImmutableHashSet<string> SyncAttributes = ImmutableHashSet.Create(
            SynchronizingNamespace + ".SyncVarAttribute", SynchronizingNamespace + ".SyncObjectAttribute");

        private static readonly ImmutableHashSet<string> ChannelComponents = ImmutableHashSet.Create(
            "FishNet.Component.Transforming.NetworkTransform", "FishNet.Component.Animating.NetworkAnimator");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(Descriptors.BodyChannel);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSymbolAction(AnalyzeField, SymbolKind.Field);
            context.RegisterSyntaxNodeAction(AnalyzeName, SyntaxKind.IdentifierName, SyntaxKind.GenericName);
        }

        private static bool InScope(Compilation compilation, SyntaxTree tree) =>
            Scope.IsRuntime(compilation, tree) && (tree.FilePath ?? string.Empty).Replace('\\', '/').Contains(BodyRoot);

        private static void AnalyzeField(SymbolAnalysisContext context)
        {
            var field = (IFieldSymbol)context.Symbol;
            if (field.IsImplicitlyDeclared || field.Locations.Length == 0 || !field.Locations[0].IsInSource)
            {
                return;
            }

            if (!InScope(context.Compilation, field.Locations[0].SourceTree))
            {
                return;
            }

            bool synced = false;
            foreach (AttributeData attribute in field.GetAttributes())
            {
                if (attribute.AttributeClass != null && SyncAttributes.Contains(attribute.AttributeClass.ToDisplayString()))
                {
                    synced = true;
                }
            }

            // FishNet 4: SyncVar<T>, SyncList<T>, SyncDictionary<,>, … are field types, not attributes.
            if (field.Type is INamedTypeSymbol type
                && type.ContainingNamespace?.ToDisplayString() == SynchronizingNamespace
                && type.Name.StartsWith("Sync", StringComparison.Ordinal))
            {
                synced = true;
            }

            if (synced)
            {
                context.ReportDiagnostic(Diagnostic.Create(Descriptors.BodyChannel, field.Locations[0], field.Name, "is a SyncVar"));
            }
        }

        private static void AnalyzeName(SyntaxNodeAnalysisContext context)
        {
            if (!InScope(context.Compilation, context.Node.SyntaxTree))
            {
                return;
            }

            var name = (SimpleNameSyntax)context.Node;
            if (name.Parent is QualifiedNameSyntax qualified && qualified.Left == name)
            {
                return;
            }

            if (name.FirstAncestorOrSelf<UsingDirectiveSyntax>() != null)
            {
                return;
            }

            if (context.SemanticModel.GetSymbolInfo(name, context.CancellationToken).Symbol is not INamedTypeSymbol type)
            {
                return;
            }

            if (!ChannelComponents.Contains(type.ToDisplayString()))
            {
                return;
            }

            context.ReportDiagnostic(Diagnostic.Create(Descriptors.BodyChannel, name.GetLocation(), type.Name, "is its own channel"));
        }
    }
}
