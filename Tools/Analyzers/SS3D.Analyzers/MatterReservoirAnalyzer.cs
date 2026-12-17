using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace SS3D.Analyzers
{
    /// <summary>
    /// SS3D0011: matter stays in reservoirs (matter model, Decision 81 (1)). Three checks, in SS3D product code (tests are out):
    /// <list type="number">
    /// <item>A field of a <c>[MatterState]</c> type (or an array or collection of one) is declared only in a type marked
    /// <c>[MatterReservoir]</c> or <c>[MatterState]</c>, the ledger, or a job struct, or carries <c>[MatterCopy]</c>: a
    /// stated copy for a view, never put back.</item>
    /// <item>A reservoir hands out no writable view of its matter (an array, a list or other mutable collection, a native
    /// container or a span of a mix or of floats, or a <c>ref</c> return) from a non-private field or property, nor a
    /// <c>ref</c> from a method, unless that member carries <c>[SingleWriter]</c> naming who may use it. A method that
    /// returns a collection returns a copy.</item>
    /// <item>A reservoir's non-private method or setter that changes its matter, itself or through a helper of its own type,
    /// carries <c>[SingleWriter]</c>. Its matter is its instance fields of a <c>[MatterState]</c> type or a writable view of
    /// matter. Overrides, <c>Dispose</c> and the ledger interfaces' members are covered elsewhere.</item>
    /// </list>
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class MatterReservoirAnalyzer : DiagnosticAnalyzer
    {
        private const string ReservoirAttribute = "MatterReservoirAttribute";
        private const string StateAttribute = "MatterStateAttribute";
        private const string CopyAttribute = "MatterCopyAttribute";
        private const string SingleWriterAttribute = "SingleWriterAttribute";
        private const string Ledger = "MatterLedger";

        private static readonly ImmutableHashSet<string> WritableGenerics = ImmutableHashSet.Create(
            "List", "IList", "ICollection", "Dictionary", "IDictionary", "HashSet", "ISet", "Queue", "Stack", "NativeArray",
            "NativeList", "NativeSlice", "NativeHashMap", "NativeParallelHashMap", "NativeQueue", "UnsafeList", "Span");

        private static readonly ImmutableHashSet<string> Mutators = ImmutableHashSet.Create(
            "Add", "AddRange", "Insert", "Remove", "RemoveAt", "RemoveAll", "RemoveAtSwapBack", "Clear", "Set", "TryAdd", "Push",
            "Pop", "Enqueue", "Dequeue", "Sort", "Reverse", "CopyFrom", "Resize", "AddNoResize");

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Descriptors.MatterReservoir);

        public override void Initialize(AnalysisContext context)
        {
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();
            context.RegisterSymbolAction(AnalyzeField, SymbolKind.Field);
            context.RegisterSymbolAction(AnalyzeProperty, SymbolKind.Property);
            context.RegisterSymbolStartAction(StartType, SymbolKind.NamedType);
        }

        // (1) Where matter may be held.
        private static void AnalyzeField(SymbolAnalysisContext context)
        {
            var field = (IFieldSymbol)context.Symbol;
            if (field.IsConst || !InProduct(field) || !HoldsState(field.Type))
            {
                return;
            }

            // An auto-property's backing field takes the property's attributes and location.
            ISymbol shown = field.AssociatedSymbol ?? field;
            INamedTypeSymbol type = field.ContainingType;
            if (Has(type, ReservoirAttribute) || Has(type, StateAttribute) || type.Name == Ledger || IsJob(type)
                || Has(field, CopyAttribute) || Has(shown, CopyAttribute))
            {
                return;
            }

            context.ReportDiagnostic(Diagnostic.Create(Descriptors.MatterReservoir, shown.Locations.FirstOrDefault(),
                $"'{type.Name}.{shown.Name}' holds matter outside a reservoir; keep it in one marked [MatterReservoir], move it through the ledger, or mark a view's copy [MatterCopy]"));
        }

        // (2) A property handing out a writable view.
        private static void AnalyzeProperty(SymbolAnalysisContext context)
        {
            var property = (IPropertySymbol)context.Symbol;
            if (!InProduct(property) || !Has(property.ContainingType, ReservoirAttribute) || IsPrivate(property)
                || Has(property, SingleWriterAttribute))
            {
                return;
            }

            if (property.ReturnsByRef || IsMatterView(property.Type))
            {
                ReportView(context.ReportDiagnostic, property);
            }
        }

        private static void StartType(SymbolStartAnalysisContext start)
        {
            var type = (INamedTypeSymbol)start.Symbol;
            if (!Has(type, ReservoirAttribute) || !InProduct(type))
            {
                return;
            }

            ImmutableHashSet<IFieldSymbol> matter = type.GetMembers().OfType<IFieldSymbol>()
                .Where(field => !field.IsStatic && !IsReadOnlyWrapper(field.Type) && !Has(field, CopyAttribute)
                    && (HoldsState(field.Type) || IsMatterView(field.Type)))
                .ToImmutableHashSet<IFieldSymbol>(SymbolEqualityComparer.Default);
            var writes = new ConcurrentDictionary<IMethodSymbol, Location>(SymbolEqualityComparer.Default);
            var calls = new ConcurrentDictionary<IMethodSymbol, ConcurrentBag<IMethodSymbol>>(SymbolEqualityComparer.Default);

            // (2) Fields and methods handing out a writable view.
            foreach (ISymbol member in type.GetMembers())
            {
                bool view = member switch
                {
                    IFieldSymbol field => field.AssociatedSymbol == null && IsMatterView(field.Type),
                    IMethodSymbol { MethodKind: MethodKind.Ordinary } method => method.ReturnsByRef,
                    _ => false,
                };
                if (view && !IsPrivate(member) && !Has(member, SingleWriterAttribute))
                {
                    start.RegisterSymbolEndAction(end => ReportView(end.ReportDiagnostic, member));
                }
            }

            if (matter.IsEmpty)
            {
                return;
            }

            // (3) Who changes its matter.
            start.RegisterOperationBlockStartAction(block =>
            {
                // A method marked [MatterCopy] refreshes a copy (a synced list's working mirror) and changes no matter.
                if (block.OwningSymbol is not IMethodSymbol method || !SymbolEqualityComparer.Default.Equals(method.ContainingType, type)
                    || Has(method, CopyAttribute))
                {
                    return;
                }

                block.RegisterOperationAction(c => Note(method, MatterFieldOf(((IAssignmentOperation)c.Operation).Target, matter), c.Operation, writes),
                    OperationKind.SimpleAssignment, OperationKind.CompoundAssignment, OperationKind.CoalesceAssignment);
                block.RegisterOperationAction(c => Note(method, MatterFieldOf(((IIncrementOrDecrementOperation)c.Operation).Target, matter), c.Operation, writes),
                    OperationKind.Increment, OperationKind.Decrement);
                block.RegisterOperationAction(c =>
                {
                    var argument = (IArgumentOperation)c.Operation;
                    if (argument.Parameter?.RefKind is RefKind.Ref or RefKind.Out)
                    {
                        Note(method, MatterFieldOf(argument.Value, matter), argument, writes);
                    }
                }, OperationKind.Argument);
                block.RegisterOperationAction(c =>
                {
                    var invocation = (IInvocationOperation)c.Operation;
                    IMethodSymbol target = invocation.TargetMethod.OriginalDefinition;
                    if (SymbolEqualityComparer.Default.Equals(target.ContainingType, type) && !Has(target, CopyAttribute))
                    {
                        calls.GetOrAdd(method, _ => new ConcurrentBag<IMethodSymbol>()).Add(target);
                    }

                    IFieldSymbol held = MatterFieldOf(invocation.Instance, matter);
                    if (held != null && (Mutators.Contains(target.Name) || (Has(held.Type, StateAttribute) && !target.IsReadOnly && !target.IsStatic
                        && held.Type.IsValueType)))
                    {
                        Note(method, held, invocation, writes);
                    }
                }, OperationKind.Invocation);
            });

            start.RegisterSymbolEndAction(end =>
            {
                // A method changes the matter when it writes it or calls one of its own type's methods that does.
                var changing = new HashSet<IMethodSymbol>(writes.Keys, SymbolEqualityComparer.Default);
                bool grew = true;
                while (grew)
                {
                    grew = false;
                    foreach (KeyValuePair<IMethodSymbol, ConcurrentBag<IMethodSymbol>> caller in calls)
                    {
                        if (!changing.Contains(caller.Key) && caller.Value.Any(changing.Contains))
                        {
                            changing.Add(caller.Key);
                            grew = true;
                        }
                    }
                }

                foreach (IMethodSymbol method in changing)
                {
                    ISymbol shown = method.AssociatedSymbol ?? method;
                    if (method.MethodKind is MethodKind.Constructor or MethodKind.StaticConstructor || method.IsOverride || method.Name == "Dispose"
                        || IsPrivate(method) || IsPrivate(shown) || Has(method, SingleWriterAttribute) || Has(shown, SingleWriterAttribute)
                        || ImplementsLedgerInterface(method))
                    {
                        continue;
                    }

                    end.ReportDiagnostic(Diagnostic.Create(Descriptors.MatterReservoir, method.Locations.FirstOrDefault(),
                        $"'{type.Name}.{shown.Name}' changes the reservoir's matter; mark it [SingleWriter] naming the ledger or the reservoir's own solver, or make it private"));
                }
            });
        }

        private static void Note(IMethodSymbol method, IFieldSymbol field, IOperation operation, ConcurrentDictionary<IMethodSymbol, Location> writes)
        {
            if (field != null)
            {
                writes.TryAdd(method, operation.Syntax.GetLocation());
            }
        }

        // The reservoir's own matter field a write lands in: the field itself, an element of it, or a member of a mix in it.
        private static IFieldSymbol MatterFieldOf(IOperation operation, ImmutableHashSet<IFieldSymbol> matter)
        {
            while (operation != null)
            {
                switch (operation)
                {
                    case IFieldReferenceOperation field:
                        if (matter.Contains(field.Field.OriginalDefinition) && (field.Instance == null || field.Instance is IInstanceReferenceOperation))
                        {
                            return field.Field.OriginalDefinition;
                        }

                        operation = field.Instance;
                        break;
                    case IArrayElementReferenceOperation element:
                        operation = element.ArrayReference;
                        break;
                    case IPropertyReferenceOperation { Property: { IsIndexer: true } } indexer:
                        operation = indexer.Instance;
                        break;
                    case IConversionOperation conversion:
                        operation = conversion.Operand;
                        break;
                    default:
                        return null;
                }
            }

            return null;
        }

        private static void ReportView(System.Action<Diagnostic> report, ISymbol member)
        {
            report(Diagnostic.Create(Descriptors.MatterReservoir, member.Locations.FirstOrDefault(),
                $"'{member.ContainingType.Name}.{member.Name}' hands out a writable view of the reservoir; give others a read-only view (NativeArray<T>.ReadOnly, IReadOnlyList), or mark it [SingleWriter] for its own solver"));
        }

        private static bool ImplementsLedgerInterface(IMethodSymbol method)
        {
            foreach (INamedTypeSymbol face in method.ContainingType.AllInterfaces)
            {
                if (face.Name is not ("IMatterReservoirs" or "IMatterHolder"))
                {
                    continue;
                }

                foreach (ISymbol member in face.GetMembers())
                {
                    if (SymbolEqualityComparer.Default.Equals(method.ContainingType.FindImplementationForInterfaceMember(member), method))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool HoldsState(ITypeSymbol type)
        {
            switch (type)
            {
                case IArrayTypeSymbol array:
                    return HoldsState(array.ElementType);
                case INamedTypeSymbol named:
                    if (Has(named, StateAttribute))
                    {
                        return true;
                    }

                    return named.IsGenericType && named.TypeArguments.Any(HoldsState);
                default:
                    return false;
            }
        }

        private static bool IsWritableView(ITypeSymbol type) =>
            type is IArrayTypeSymbol || (type is INamedTypeSymbol { IsGenericType: true } named && WritableGenerics.Contains(named.Name));

        // A writable view of matter: of a mix, or of the floats a reservoir keeps its moles and heat in.
        private static bool IsMatterView(ITypeSymbol type)
        {
            if (!IsWritableView(type))
            {
                return false;
            }

            ITypeSymbol element = type is IArrayTypeSymbol array ? array.ElementType : ((INamedTypeSymbol)type).TypeArguments.Last();
            return HoldsState(element) || element.SpecialType is SpecialType.System_Single or SpecialType.System_Double;
        }

        private static bool IsReadOnlyWrapper(ITypeSymbol type) =>
            type is INamedTypeSymbol named && (named.Name.StartsWith("IReadOnly", System.StringComparison.Ordinal) || named.Name == "ReadOnlyCollection");

        private static bool IsJob(INamedTypeSymbol type) =>
            type.IsValueType && type.AllInterfaces.Any(face => face.Name.StartsWith("IJob", System.StringComparison.Ordinal));

        private static bool IsPrivate(ISymbol symbol) => symbol.DeclaredAccessibility is Accessibility.Private or Accessibility.NotApplicable;

        private static bool InProduct(ISymbol symbol) => symbol.Locations.Any(location => location.IsInSource && Scope.IsProduct(location.SourceTree));

        private static bool Has(ISymbol symbol, string attribute) =>
            symbol.GetAttributes().Any(data => data.AttributeClass?.Name == attribute);
    }
}
