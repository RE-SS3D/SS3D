using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace SS3D.Analyzers
{
    /// <summary>
    /// SS3D0009: state with one owner is written only by its owner. A member marked <c>[SingleWriter("Full.Type.Name", …)]</c>
    /// may be written only from its declaring type and the named writers: assignment, <c>ref</c>/<c>out</c>, increment, compound
    /// assignment, a mutating call on a SyncType or collection it holds, or a call of a marked method. <see cref="Table"/>
    /// holds the Unity and FishNet members that carry the same convention and can't carry the attribute.
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class SingleWriterAnalyzer : DiagnosticAnalyzer
    {
        private const string AttributeName = "SS3D.Attributes.SingleWriterAttribute";

        /// <summary>Calls that change the SyncType or collection they are called on.</summary>
        private static readonly ImmutableHashSet<string> Mutators = ImmutableHashSet.Create(
            "Add", "AddRange", "Insert", "Remove", "RemoveAt", "RemoveAll", "Clear", "Dirty", "DirtyAll", "Set", "TryAdd",
            "Push", "Pop", "Enqueue", "Dequeue", "Sort", "Reverse");

        /// <summary>
        /// Members outside SS3D with one writer by convention: the declaring type's full name, the member, its writers.
        /// Each owner adds its entry in the PR that creates it (contributor-scale debt A6).
        /// </summary>
        private static readonly ImmutableArray<(string Type, string Member, ImmutableArray<string> Writers)> Table =
            ImmutableArray<(string, string, ImmutableArray<string>)>.Empty;

        private static readonly SymbolDisplayFormat FullName = new(
            typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces);

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Descriptors.SingleWriter);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterCompilationStartAction(start =>
            {
                INamedTypeSymbol attribute = start.Compilation.GetTypeByMetadataName(AttributeName);
                start.RegisterOperationAction(c => AnalyzeWrite(c, attribute, ((IAssignmentOperation)c.Operation).Target),
                    OperationKind.SimpleAssignment, OperationKind.CompoundAssignment, OperationKind.CoalesceAssignment);
                start.RegisterOperationAction(c => AnalyzeWrite(c, attribute, ((IIncrementOrDecrementOperation)c.Operation).Target),
                    OperationKind.Increment, OperationKind.Decrement);
                start.RegisterOperationAction(c => AnalyzeArgument(c, attribute), OperationKind.Argument);
                start.RegisterOperationAction(c => AnalyzeInvocation(c, attribute), OperationKind.Invocation);
            });
        }

        private static void AnalyzeArgument(OperationAnalysisContext context, INamedTypeSymbol attribute)
        {
            var argument = (IArgumentOperation)context.Operation;
            if (argument.Parameter != null && argument.Parameter.RefKind is RefKind.Ref or RefKind.Out)
            {
                AnalyzeWrite(context, attribute, argument.Value);
            }
        }

        private static void AnalyzeInvocation(OperationAnalysisContext context, INamedTypeSymbol attribute)
        {
            var invocation = (IInvocationOperation)context.Operation;
            if (TryGetOwner(invocation.TargetMethod.OriginalDefinition, attribute, out ISymbol owned, out ImmutableArray<string> writers))
            {
                Check(context, owned, writers);
                return;
            }

            if (Mutators.Contains(invocation.TargetMethod.Name) && MemberOf(invocation.Instance) is { } held
                && TryGetOwner(held, attribute, out owned, out writers))
            {
                Check(context, owned, writers);
            }
        }

        private static void AnalyzeWrite(OperationAnalysisContext context, INamedTypeSymbol attribute, IOperation target)
        {
            ISymbol member = MemberOf(target);
            if (member == null)
            {
                return;
            }

            if (TryGetOwner(member, attribute, out ISymbol owned, out ImmutableArray<string> writers))
            {
                Check(context, owned, writers);
                return;
            }

            // A SyncType's own members (`_holder.Value = …`) belong to the field that holds it.
            ISymbol holder = target switch
            {
                IPropertyReferenceOperation property => MemberOf(property.Instance),
                IFieldReferenceOperation field => MemberOf(field.Instance),
                _ => null,
            };
            if (holder != null && TryGetOwner(holder, attribute, out owned, out writers))
            {
                Check(context, owned, writers);
            }
        }

        private static ISymbol MemberOf(IOperation operation) => operation switch
        {
            IFieldReferenceOperation field => field.Field,
            IPropertyReferenceOperation property => property.Property,
            _ => null,
        };

        private static bool TryGetOwner(ISymbol member, INamedTypeSymbol attribute, out ISymbol owned, out ImmutableArray<string> writers)
        {
            owned = member.OriginalDefinition;
            writers = default;
            if (attribute != null)
            {
                AttributeData data = owned.GetAttributes().FirstOrDefault(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, attribute));
                if (data != null)
                {
                    writers = data.ConstructorArguments.Length == 1 && data.ConstructorArguments[0].Kind == TypedConstantKind.Array
                        ? data.ConstructorArguments[0].Values.Select(v => v.Value as string).Where(v => v != null).ToImmutableArray()
                        : ImmutableArray<string>.Empty;
                    return true;
                }
            }

            string type = owned.ContainingType?.ToDisplayString(FullName);
            foreach ((string Type, string Member, ImmutableArray<string> Writers) entry in Table)
            {
                if (entry.Type == type && entry.Member == owned.Name)
                {
                    writers = entry.Writers;
                    return true;
                }
            }

            return false;
        }

        private static void Check(OperationAnalysisContext context, ISymbol owned, ImmutableArray<string> writers)
        {
            if (!Scope.IsProduct(context.Operation.Syntax.SyntaxTree))
            {
                return;
            }

            INamedTypeSymbol declaring = owned.ContainingType;
            for (INamedTypeSymbol type = context.ContainingSymbol as INamedTypeSymbol ?? context.ContainingSymbol?.ContainingType;
                 type != null;
                 type = type.ContainingType)
            {
                if (SymbolEqualityComparer.Default.Equals(type.OriginalDefinition, declaring?.OriginalDefinition)
                    || writers.Contains(type.ToDisplayString(FullName)))
                {
                    return;
                }
            }

            string writer = (context.ContainingSymbol as INamedTypeSymbol ?? context.ContainingSymbol?.ContainingType)?.Name ?? "this code";
            string allowed = string.Join(", ", new[] { declaring?.Name }.Concat(writers.Select(w => w.Substring(w.LastIndexOf('.') + 1))));
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.SingleWriter, context.Operation.Syntax.GetLocation(),
                $"{declaring?.Name}.{owned.Name}", writer, allowed));
        }
    }
}
