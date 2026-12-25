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
    /// <para>
    /// An item leaves the network only through <c>ItemLifecycle.ServerDelete</c>, which deletes what it holds first and
    /// never lets it go: a FishNet <c>Despawn</c> of an Item, its <c>gameObject</c> or its <c>NetworkObject</c> anywhere
    /// else is flagged (contributor-scale debt D-15, D-22). A despawn through an untyped GameObject is caught at run time
    /// in development builds.
    /// </para>
    /// <para>
    /// An item goes into the world only through <c>ItemLifecycle.ServerReleaseToWorld</c> or <c>ServerTrack</c>, which take
    /// it out of its container and put it on the map: a <c>TryPlaceItem</c> that passes a live item (<c>existingItem</c>)
    /// anywhere else is a hand-rolled release and is flagged (D-13). Placing a new item from an asset, as the map editor
    /// does, passes none.
    /// </para>
    /// <para>
    /// A body's colliders and the lights it wears or holds go on and off only through <c>BodyPhysics</c> and
    /// <c>BodyLight</c>, which share them between reasons (contributor-scale debt K1, K3), its CharacterController only
    /// through <c>CharacterControllerOwnership</c> (K2), and its Animator and layer weights through <c>BodyAnimator</c> (F4). Furniture and effects switch
    /// their own, so <see cref="AnalyzeBodyState"/> looks only at code that belongs to the body.
    /// </para>
    /// </summary>
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class SingleWriterAnalyzer : DiagnosticAnalyzer
    {
        private const string AttributeName = "SS3D.Attributes.SingleWriterAttribute";

        private const string BodyPhysicsType = "SS3D.Systems.Entities.Humanoid.Body.BodyPhysics";
        private const string BodyAnimatorType = "SS3D.Systems.Entities.Humanoid.Body.BodyAnimator";

        /// <summary>Calls that change the SyncType or collection they are called on.</summary>
        private static readonly ImmutableHashSet<string> Mutators = ImmutableHashSet.Create(
            "Add", "AddRange", "Insert", "Remove", "RemoveAt", "RemoveAll", "Clear", "Dirty", "DirtyAll", "Set", "TryAdd",
            "Push", "Pop", "Enqueue", "Dequeue", "Sort", "Reverse");

        // The writer lists come before Table, which reads them as it initializes.

        /// <summary>The applier, the one writer of an item's transform sync.</summary>
        private static readonly ImmutableArray<string> ItemPlacement = ImmutableArray.Create("SS3D.Systems.Inventory.Items.ItemPlacementApplier");

        /// <summary>
        /// Who hides a renderer: <c>RendererHiding</c>, which shares it between reasons, and the components that own a
        /// renderer nothing else hides (a wall's pane, a tracer, a preview booth) or reset a local copy of one.
        /// </summary>
        private static readonly ImmutableArray<string> RenderingOff = ImmutableArray.Create(
            "SS3D.Rendering.URP.RendererHiding",
            "SS3D.Systems.Tile.Connections.DualGrid.DualGridWallConnector",
            "SS3D.Systems.Entities.Character.CharacterPreviewBooth",
            "SS3D.Systems.StructuralDamage.StructuralIntegrityPresenter",
            "SS3D.Systems.StructuralDamage.WallDamagePieces",
            "SS3D.Systems.Combat.BulletTracerVfx",
            "SS3D.Systems.Combat.Interactions.MagazineDrop",
            "SS3D.Systems.Inventory.Items.ItemPlacementApplier",
            "SS3D.Systems.Inventory.Containers.Editor.ItemPoseRenderer");

        /// <summary>
        /// Who may switch a renderer off: on a host FishNet writes <c>enabled</c> on a NetworkObject's renderers when it shows
        /// the object, so SS3D hides those only through <c>RendererHiding</c> (Phase D, D-16, D-18). These own renderers no
        /// NetworkObject's cache holds (outlines, wind, tracers, local copies, editor bakes), or run on a dedicated server
        /// only (<c>ServerVisualsUtility</c>, <c>EmissiveMaterialController</c>).
        /// </summary>
        private static readonly ImmutableArray<string> RendererEnabled = ImmutableArray.Create(
            "SS3D.Systems.Tile.ServerVisualsUtility",
            "SS3D.Rendering.EmissiveMaterialController",
            "SS3D.Systems.Interactions.InteractionOutlineView",
            "SS3D.Systems.Atmospherics.AtmosWindView",
            "SS3D.Systems.Combat.BulletTracerVfx",
            "SS3D.Systems.Combat.EnergyWeaponVfx",
            "SS3D.Systems.Firefighting.ExtinguisherSprayVfx",
            "SS3D.Systems.Entities.Character.CharacterPreviewBooth",
            "SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerHeldItem",
            "SS3D.Systems.Combat.Interactions.MagazineDrop",
            "SS3D.Systems.Inventory.Items.ItemPlacementApplier",
            "SS3D.Systems.Entities.Editor.HumanBodyPartsPrefabSetup",
            "SS3D.Systems.Construction.Editor.GirderStageRecipe",
            "SS3D.Systems.Construction.Editor.FloorTileItemRecipe",
            "SS3D.Systems.Health.Editor.BodyPartBakeRecipe",
            "SS3D.Systems.Inventory.Containers.Editor.JanitorPrefabSetup");

        /// <summary>Who sets a body bone, item or other rigidbody kinematic. A body's bones have one writer, <c>BodyPhysics</c> (K1); <c>ItemPhysics</c> takes over the items'.</summary>
        private static readonly ImmutableArray<string> Kinematic = ImmutableArray.Create(
            BodyPhysicsType,
            "SS3D.Systems.Inventory.Items.Item",
            "SS3D.Systems.Inventory.Items.ItemPhysics",
            "SS3D.Systems.Entities.Character.OfflineHumanoid",
            "SS3D.Systems.Npc.NpcMover",
            "SS3D.Systems.Tile.TileMapCreator.ConstructionHologram",
            "SS3D.Editor.HumanoidClipBakeUtility",
            "SS3D.Systems.Cargo.Editor.SupplyCrateSetup",
            "SS3D.Systems.Inventory.Containers.Editor.FurnitureDragPrefabSetup",
            "SS3D.Systems.Npc.Editor.NpcPrefabBuilder");

        /// <summary>Who switches a body's collider: the owner, and the animation viewer's twin, whose hit volumes are its own.</summary>
        private static readonly ImmutableArray<string> BodyColliders = ImmutableArray.Create(
            BodyPhysicsType,
            "SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerTwinRagdoll");

        /// <summary>Who switches a body's CharacterController: the one rule for it (K2), which also switches it for a single move.</summary>
        private static readonly ImmutableArray<string> BodyControllers = ImmutableArray.Create(
            "SS3D.Systems.Entities.Humanoid.CharacterControllerOwnership");

        /// <summary>Items with a light of their own, dark while their holder is stowed. A new one is added here.</summary>
        private static readonly ImmutableArray<string> HeldLights = ImmutableArray.Create(
            "SS3D.Systems.Inventory.Items.Generic.HandheldLightVisuals",
            "SS3D.Systems.Construction.WeldingToolVisuals",
            "SS3D.Systems.Combat.StunBatonVisuals");

        private static readonly ImmutableArray<string> BodyLights = ImmutableArray.Create("SS3D.Systems.Entities.Humanoid.Body.BodyLight");

        /// <summary>Who switches a body's Animator on or off. <c>BodyAnimator</c> (F4), and the lobby's and the animation viewer's own bodies. A door's Animator is no body's: its owner is <c>AirlockPanelMotion</c>.</summary>
        private static readonly ImmutableArray<string> AnimatorEnabled = ImmutableArray.Create(
            BodyAnimatorType,
            "SS3D.Systems.Entities.Character.OfflineHumanoid",
            "SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ProceduralAnimationViewer",
            "SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerTwinFloor",
            "SS3D.Systems.Inventory.Containers.Editor.HumanReferencePose",
            "SS3D.Systems.Furniture.AirlockPanelMotion");

        /// <summary>Who sets an Animator layer weight. <c>BodyAnimator</c> (F4), and the animation viewer on its twin.</summary>
        private static readonly ImmutableArray<string> LayerWeights = ImmutableArray.Create(
            BodyAnimatorType,
            "SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerClipCapture",
            "SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerDownedCapture",
            "SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerHits",
            "SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerInjuryCapture",
            "SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerTwin",
            "SS3D.Systems.Entities.Humanoid.Procedural.Viewer.ViewerTwinFloor");


        /// <summary>
        /// Members outside SS3D with one writer by convention: the declaring type's full name, the member, its writers.
        /// Each owner adds its entry in the PR that creates it (contributor-scale debt A6).
        /// </summary>
        private static readonly ImmutableArray<(string Type, string Member, ImmutableArray<string> Writers)> Table =
            ImmutableArray.Create(
                // An item's NetworkTransform syncs while it is loose or in a pipe and stops while it is stored (Phase D, D-21).
                ("FishNet.Component.Transforming.NetworkTransform", "SetSynchronizePosition", ItemPlacement),
                ("FishNet.Component.Transforming.NetworkTransform", "SetSynchronizeRotation", ItemPlacement),
                // Renderer hiding goes through RendererHiding's reasons, so one owner showing a renderer never undoes
                // another's hide (Phase D, D-18, D-22).
                ("UnityEngine.Renderer", "forceRenderingOff", RenderingOff),
                ("UnityEngine.Renderer", "enabled", RendererEnabled),
                // The body's and items' local state (K4): kinematic bones and the Animator. A table entry can't see
                // whether a component is under a body or item root, so each list holds every writer SS3D has. Most writers of Collider.enabled and Light.enabled are furniture and
                // effects, so the body's are checked by where the writing code lives (AnalyzeBodyState). Animator.enabled is Behaviour.enabled, matched by the type it is reached through.
                ("UnityEngine.Rigidbody", "isKinematic", Kinematic),
                ("UnityEngine.Animator", "enabled", AnimatorEnabled),
                ("UnityEngine.Animator", "SetLayerWeight", LayerWeights));

        private const string ItemType = "SS3D.Systems.Inventory.Items.Item";

        private static readonly ImmutableArray<string> ItemDespawners = ImmutableArray.Create("SS3D.Systems.Inventory.Items.ItemLifecycle");

        /// <summary>The map's placement call, and who may hand it a live item: the lifecycle, and the map's own plumbing.</summary>
        private const string PlaceItemMethod = "TryPlaceItem";

        private static readonly ImmutableArray<string> ItemTrackers = ImmutableArray.Create(
            "SS3D.Systems.Inventory.Items.ItemLifecycle",
            "SS3D.Systems.Tile.ConstructionService",
            "SS3D.Systems.Tile.TileSubSystem");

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
            if (TryGetOwner(invocation.TargetMethod.OriginalDefinition, attribute, out ISymbol owned, out ImmutableArray<string> writers, invocation.Instance?.Type))
            {
                Check(context, owned, writers, invocation.Instance?.Type);
                return;
            }

            if (invocation.TargetMethod.Name == "Despawn" && IsFishNet(invocation.TargetMethod.ContainingType)
                && (RefersToItem(invocation.Instance) || invocation.Arguments.Any(argument => RefersToItem(argument.Value))))
            {
                CheckWriter(context, ItemDespawners, "Item despawn", "ItemLifecycle.ServerDelete");
                return;
            }

            if (invocation.TargetMethod.Name == PlaceItemMethod && IsSs3dTile(invocation.TargetMethod.ContainingType)
                && invocation.Arguments.Any(argument => argument.Parameter?.Name == "existingItem"
                    && argument.ArgumentKind != ArgumentKind.DefaultValue && !IsNullConstant(argument.Value)))
            {
                CheckWriter(context, ItemTrackers, "Putting a live item on the map", "ItemLifecycle.ServerReleaseToWorld");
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
            if (member != null && TryGetOwner(member, attribute, out ISymbol owned, out ImmutableArray<string> writers, ReceiverOf(target)))
            {
                Check(context, owned, writers, ReceiverOf(target));
                return;
            }

            if (AnalyzeBodyState(context, member, ReceiverOf(target)))
            {
                return;
            }

            // A SyncType's own members (`_holder.Value = …`) and an array's elements (`_moles[i] = …`) belong to the field
            // that holds them.
            ISymbol holder = target switch
            {
                IPropertyReferenceOperation property => MemberOf(property.Instance),
                IFieldReferenceOperation field => MemberOf(field.Instance),
                IArrayElementReferenceOperation element => MemberOf(element.ArrayReference),
                _ => null,
            };
            if (holder != null && TryGetOwner(holder, attribute, out owned, out writers))
            {
                Check(context, owned, writers);
            }
        }

        /// <summary>A body's collider, controller or light switched by the body's own code.</summary>
        private static bool AnalyzeBodyState(OperationAnalysisContext context, ISymbol member, ITypeSymbol receiver)
        {
            if (member?.Name != "enabled" || receiver == null || !IsBodyCode(WriterOf(context)))
            {
                return false;
            }

            if (DerivesFrom(receiver, "UnityEngine.Light"))
            {
                CheckWriter(context, BodyLights, "Light.enabled", "BodyLight.Switch");
                return true;
            }

            if (DerivesFrom(receiver, "UnityEngine.CharacterController"))
            {
                CheckWriter(context, BodyControllers, "CharacterController.enabled", "CharacterControllerOwnership");
                return true;
            }

            if (DerivesFrom(receiver, "UnityEngine.Collider"))
            {
                CheckWriter(context, BodyColliders, "Collider.enabled", "BodyPhysics");
                return true;
            }

            return false;
        }

        /// <summary>The humanoid, its health, and the items it holds that shine.</summary>
        private static bool IsBodyCode(INamedTypeSymbol writer)
        {
            string name = writer?.ToDisplayString(FullName) ?? string.Empty;
            return name.StartsWith("SS3D.Systems.Entities.Humanoid.", System.StringComparison.Ordinal)
                || name.StartsWith("SS3D.Systems.Health.", System.StringComparison.Ordinal)
                || HeldLights.Contains(name);
        }

        private static INamedTypeSymbol WriterOf(OperationAnalysisContext context) =>
            context.ContainingSymbol as INamedTypeSymbol ?? context.ContainingSymbol?.ContainingType;

        private static bool IsFishNet(INamedTypeSymbol type) =>
            type != null && type.ToDisplayString(FullName).StartsWith("FishNet.", System.StringComparison.Ordinal);

        /// <summary>An Item, or its <c>gameObject</c>, <c>GameObject</c> or <c>NetworkObject</c>.</summary>
        private static bool RefersToItem(IOperation operation)
        {
            while (operation is IConversionOperation conversion)
            {
                operation = conversion.Operand;
            }

            if (operation == null)
            {
                return false;
            }

            if (IsItem(operation.Type))
            {
                return true;
            }

            return operation is IPropertyReferenceOperation property
                && property.Property.Name is "gameObject" or "GameObject" or "NetworkObject"
                && property.Instance != null && IsItem(property.Instance.Type);
        }

        private static bool IsItem(ITypeSymbol type)
        {
            for (ITypeSymbol current = type; current != null; current = current.BaseType)
            {
                if (current.ToDisplayString(FullName) == ItemType)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsSs3dTile(INamedTypeSymbol type) =>
            type != null && type.ToDisplayString(FullName).StartsWith("SS3D.Systems.Tile.", System.StringComparison.Ordinal);

        private static bool IsNullConstant(IOperation operation)
        {
            while (operation is IConversionOperation conversion)
            {
                operation = conversion.Operand;
            }

            return operation != null && operation.ConstantValue.HasValue && operation.ConstantValue.Value == null;
        }

        private static void CheckWriter(OperationAnalysisContext context, ImmutableArray<string> writers, string what, string instead)
        {
            if (!Scope.IsProduct(context.Operation.Syntax.SyntaxTree))
            {
                return;
            }

            INamedTypeSymbol writer = WriterOf(context);
            for (INamedTypeSymbol type = writer; type != null; type = type.ContainingType)
            {
                if (writers.Contains(type.ToDisplayString(FullName)))
                {
                    return;
                }
            }

            context.ReportDiagnostic(Diagnostic.Create(Descriptors.SingleWriter, context.Operation.Syntax.GetLocation(),
                what, writer?.Name ?? "this code", instead));
        }

        /// <summary>
        /// The type a member is reached through: <c>Animator.enabled</c> is <c>Behaviour.enabled</c>,
        /// so a table entry names the receiver's type. A write through a variable typed as the base (<c>Behaviour b</c>) isn't seen.
        /// </summary>
        private static ITypeSymbol ReceiverOf(IOperation operation) => operation switch
        {
            IPropertyReferenceOperation property => property.Instance?.Type,
            IFieldReferenceOperation field => field.Instance?.Type,
            _ => null,
        };

        /// <summary>The short name of the table entry a base member (<c>Behaviour.enabled</c>) matched through its receiver, else null.</summary>
        private static string TableTypeReachedThrough(ISymbol owned, ITypeSymbol receiver)
        {
            string declaring = owned.ContainingType?.ToDisplayString(FullName);
            foreach ((string Type, string Member, ImmutableArray<string> Writers) entry in Table)
            {
                if (entry.Member == owned.Name && entry.Type != declaring && DerivesFrom(receiver, entry.Type))
                {
                    return entry.Type.Substring(entry.Type.LastIndexOf('.') + 1);
                }
            }

            return null;
        }

        private static bool DerivesFrom(ITypeSymbol type, string fullName)
        {
            for (ITypeSymbol current = type; current != null; current = current.BaseType)
            {
                if (current.ToDisplayString(FullName) == fullName)
                {
                    return true;
                }
            }

            return false;
        }

        private static ISymbol MemberOf(IOperation operation) => operation switch
        {
            IFieldReferenceOperation field => field.Field,
            IPropertyReferenceOperation property => property.Property,
            _ => null,
        };

        private static bool TryGetOwner(ISymbol member, INamedTypeSymbol attribute, out ISymbol owned, out ImmutableArray<string> writers,
            ITypeSymbol receiver = null)
        {
            owned = member.OriginalDefinition;
            writers = default;
            if (attribute != null)
            {
                AttributeData data = owned.GetAttributes().FirstOrDefault(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, attribute));
                if (data != null)
                {
                    writers = WritersOf(data);
                    return true;
                }
            }

            // A marked interface member marks every implementation: a call on the concrete type is the same write.
            if (attribute != null && owned is IMethodSymbol { IsStatic: false } method && method.ContainingType is { TypeKind: not TypeKind.Interface } implementor)
            {
                foreach (INamedTypeSymbol contract in implementor.AllInterfaces)
                {
                    foreach (ISymbol candidate in contract.GetMembers(method.Name))
                    {
                        AttributeData mark = candidate.GetAttributes().FirstOrDefault(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, attribute));
                        if (mark != null && SymbolEqualityComparer.Default.Equals(implementor.FindImplementationForInterfaceMember(candidate)?.OriginalDefinition, method))
                        {
                            writers = WritersOf(mark);
                            return true;
                        }
                    }
                }
            }

            string type = owned.ContainingType?.ToDisplayString(FullName);
            foreach ((string Type, string Member, ImmutableArray<string> Writers) entry in Table)
            {
                if (entry.Member == owned.Name && (entry.Type == type || DerivesFrom(receiver, entry.Type)))
                {
                    writers = entry.Writers;
                    return true;
                }
            }

            return false;
        }

        private static ImmutableArray<string> WritersOf(AttributeData data) =>
            data.ConstructorArguments.Length == 1 && data.ConstructorArguments[0].Kind == TypedConstantKind.Array
                ? data.ConstructorArguments[0].Values.Select(v => v.Value as string).Where(v => v != null).ToImmutableArray()
                : ImmutableArray<string>.Empty;

        private static void Check(OperationAnalysisContext context, ISymbol owned, ImmutableArray<string> writers, ITypeSymbol receiver = null)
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
            string shown = TableTypeReachedThrough(owned, receiver) ?? declaring?.Name;
            string allowed = string.Join(", ", new[] { shown }.Concat(writers.Select(w => w.Substring(w.LastIndexOf('.') + 1))));
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.SingleWriter, context.Operation.Syntax.GetLocation(),
                $"{shown}.{owned.Name}", writer, allowed));
        }
    }
}
