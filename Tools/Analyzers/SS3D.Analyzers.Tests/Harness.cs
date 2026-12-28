using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace SS3D.Analyzers.Tests
{
    /// <summary>
    /// Compiles a snippet against stubs of the Unity, FishNet and SS3D types the rules resolve by full name,
    /// runs one analyzer, and returns "ID:line" for each diagnostic. Stubs keep the tests Unity-free.
    /// </summary>
    internal static class Harness
    {
        public const string RuntimePath = "Assets/Scripts/SS3D/Systems/Sample.cs";
        public const string EditorPath = "Assets/Scripts/SS3D/Systems/Cargo/Editor/Sample.cs";
        public const string TestPath = "Assets/Scripts/Tests/EditMode/Sample.cs";
        public const string BodyPath = "Assets/Scripts/SS3D/Systems/Entities/Humanoid/Body/Sample.cs";
        public const string BodyEditorPath = "Assets/Scripts/SS3D/Systems/Entities/Humanoid/Editor/Sample.cs";
        public const string UiPath = "Assets/Scripts/SS3D/UI/Lobby/Sample.cs";
        public const string ExternalPath = "Assets/Scripts/External/Sample.cs";

        private const string Stubs = @"
namespace SS3D.Systems.Tile
{
    public struct TileCoord { }
}
namespace UnityEngine
{
    public struct Vector2Int { }
    public struct Vector3Int { }
    public class Object
    {
        public static T FindObjectOfType<T>() where T : Object => null;
        public static T[] FindObjectsOfType<T>() where T : Object => null;
        public static T FindFirstObjectByType<T>() where T : Object => null;
        public static T FindAnyObjectByType<T>() where T : Object => null;
    }
    public class GameObject : Object
    {
        public static GameObject Find(string name) => null;
        public static GameObject FindWithTag(string tag) => null;
    }
    public static class Resources
    {
        public static T[] FindObjectsOfTypeAll<T>() where T : Object => null;
    }
    public class Component : Object { public T GetComponent<T>() => default; public GameObject gameObject => null; }
    public class Behaviour : Component { public bool enabled { get; set; } }
    public sealed class Light : Behaviour { }
    public class Camera : Behaviour { public Vector3 WorldToScreenPoint(Vector3 p) => default; public Vector3 WorldToViewportPoint(Vector3 p) => default; }
    public class Animator : Behaviour { public void SetLayerWeight(int layer, float weight) { } }
    public class Rigidbody : Component { public bool isKinematic { get; set; } }
    public class Collider : Component { public bool enabled { get; set; } }
    public class BoxCollider : Collider { }
    public class CharacterController : Collider { }
    public struct Color { public Color(float r, float g, float b, float a = 1f) { } }
    public struct Color32 { public Color32(byte r, byte g, byte b, byte a) { } }
    public class MonoBehaviour : Behaviour { }
    public class Renderer : Component { public bool enabled { get; set; } public bool forceRenderingOff { get; set; } }
    public class LineRenderer : Renderer { }
    [System.AttributeUsage(System.AttributeTargets.Class, AllowMultiple = true)]
    public sealed class RequireComponent : System.Attribute { public RequireComponent(System.Type t) { } }
    public struct Vector3 { }
    public struct Quaternion { }
    [System.AttributeUsage(System.AttributeTargets.Field)]
    public sealed class SerializeField : System.Attribute { }
}
namespace SS3D.Systems.Shuttles { public struct GridPoint { } }
namespace UnityEngine.UI { public class Image : UnityEngine.MonoBehaviour { } }
namespace UnityEngine.UIElements
{
    public enum StyleKeyword { Undefined, Null, Auto, None, Initial }
    public struct StyleColor
    {
        public StyleColor(UnityEngine.Color c) { }
        public StyleColor(StyleKeyword k) { }
        public static implicit operator StyleColor(UnityEngine.Color c) => default;
        public static implicit operator StyleColor(StyleKeyword k) => default;
    }
    public struct StyleLength
    {
        public static implicit operator StyleLength(float v) => default;
        public static implicit operator StyleLength(StyleKeyword k) => default;
    }
    public interface IStyle
    {
        StyleColor color { get; set; }
        StyleColor backgroundColor { get; set; }
        StyleColor borderTopColor { get; set; }
        StyleLength fontSize { get; set; }
        StyleLength width { get; set; }
    }
    public class VisualElement { public IStyle style => null; }
}
namespace TMPro { public class TMP_Text : UnityEngine.MonoBehaviour { public string text; } }
namespace FishNet.Object
{
    public class NetworkObject : UnityEngine.MonoBehaviour { }
    public class NetworkBehaviour : UnityEngine.MonoBehaviour
    {
        public NetworkObject NetworkObject => null;
        public FishNet.Managing.Server.ServerManager ServerManager => null;
        public void Despawn() { }
        [System.Obsolete(""Use IsServerInitialized. Note the difference between IsServerInitialized and IsServerStarted."")]
        public bool IsServer => IsServerInitialized;
        public bool IsServerInitialized => false;
    }
    [System.AttributeUsage(System.AttributeTargets.Method)]
    public class ServerAttribute : System.Attribute { }
    [System.AttributeUsage(System.AttributeTargets.Method)]
    public class ClientAttribute : System.Attribute { public bool RequireOwnership; }
    [System.AttributeUsage(System.AttributeTargets.Method)]
    public class ServerRpcAttribute : System.Attribute { public bool RequireOwnership = true; }
    [System.AttributeUsage(System.AttributeTargets.Method)]
    public class ReplicateAttribute : System.Attribute { }
}
namespace FishNet.Managing.Server
{
    public class ServerManager
    {
        public void Despawn(UnityEngine.GameObject go) { }
        public void Despawn(FishNet.Object.NetworkObject nob) { }
    }
}
namespace SS3D.Systems.Inventory.Items
{
    public class Item : FishNet.Object.NetworkBehaviour { public UnityEngine.GameObject GameObject => null; }
    public class PowerCell : Item { }
}
namespace FishNet.Serializing
{
    public class PooledWriter : System.IDisposable { public void Dispose() { } }
    public static class WriterPool { public static PooledWriter Retrieve() => null; }
}
namespace FishNet.Object.Synchronizing
{
    public class SyncVarAttribute : System.Attribute { public string OnChange; }
    public class SyncObjectAttribute : System.Attribute { }
    public class SyncVar<T>
    {
        public SyncVar() { }
        public SyncVar(T initial) { }
        public T Value { get; set; }
        public event System.Action<T, T, bool> OnChange;
    }
    public class SyncList<T> { }
}
namespace FishNet.Component.Transforming
{
    public class NetworkTransform : FishNet.Object.NetworkBehaviour
    {
        public void SetSynchronizePosition(bool value) { }
        public void SetSynchronizeRotation(bool value) { }
    }
}
namespace FishNet.Component.Animating { public class NetworkAnimator : FishNet.Object.NetworkBehaviour { } }
namespace Coimbra.Services.Events
{
    public struct EventContext { }
    public delegate void EventContextHandler<T>(ref EventContext context, in T e);
}
namespace Coimbra.Services.PlayerLoopEvents
{
    public interface IPlayerLoopEvent { }
    public struct PreLateUpdateEvent : IPlayerLoopEvent
    {
        public static void AddListener(Coimbra.Services.Events.EventContextHandler<PreLateUpdateEvent> handler) { }
    }
    public struct FirstFixedUpdateEvent : IPlayerLoopEvent { }
    public struct LateUpdateEvent : IPlayerLoopEvent
    {
        public static void AddListener(Coimbra.Services.Events.EventContextHandler<LateUpdateEvent> handler) { }
    }
}
namespace SS3D.Core.Behaviours
{
    public class Actor : UnityEngine.MonoBehaviour { protected virtual void OnAwake() { } protected virtual void OnStart() { } }
    public class SubSystem : Actor, SS3D.Core.ISubSystem { }
    public class NetworkSubSystem : Actor, SS3D.Core.ISubSystem { }
}
namespace SS3D.Core
{
    public interface ISubSystem { }
    public static class SubSystems { public static T Get<T>() where T : class, ISubSystem => null; }
}
namespace SS3D.Systems.Substances
{
    [System.AttributeUsage(System.AttributeTargets.Class | System.AttributeTargets.Struct | System.AttributeTargets.Method
        | System.AttributeTargets.Constructor | System.AttributeTargets.Property)]
    public sealed class ReagentIdBoundaryAttribute : System.Attribute { public ReagentIdBoundaryAttribute(string reason) { } }
    public class SubstanceContainer
    {
        public SubstanceContainer() { }
        public SubstanceContainer(string reagentId) { }
        public float Add(string reagentId, float volumeMl) => 0f;
        public float Add(ushort reagent, float volumeMl) => 0f;
    }
}
namespace SS3D.Attributes
{
    public enum AuthorityKind { Admin, ServerDerived, Unchecked }
    [System.AttributeUsage(System.AttributeTargets.Method)]
    public sealed class AuthorityCheckAttribute : System.Attribute
    {
        public AuthorityCheckAttribute(AuthorityKind kind, string reason) { }
    }
    public sealed class SingleWriterAttribute : System.Attribute
    {
        public SingleWriterAttribute(params string[] writers) { }
    }
    public sealed class MatterReservoirAttribute : System.Attribute { }
    public sealed class MatterStateAttribute : System.Attribute { }
    public sealed class MatterCopyAttribute : System.Attribute { public MatterCopyAttribute(string why) { } }
    public sealed class SessionScopedAttribute : System.Attribute { }
    public sealed class RoundScopedAttribute : System.Attribute { }
    public sealed class NotTileKeyedAttribute : System.Attribute { public NotTileKeyedAttribute(string reason) { } }
    public sealed class ProcessScopedAttribute : System.Attribute { public ProcessScopedAttribute(string reason) { } }
    public enum StateScope { Domain, Session, Round }
    public enum ResetExpect { Empty, Clears }
    public sealed class SessionResetAttribute : System.Attribute { public SessionResetAttribute(StateScope scope, ResetExpect expect) { } }
}
namespace Unity.Collections
{
    public struct NativeArray<T> { public T this[int i] { get => default; set { } } public ReadOnly AsReadOnly() => default; public struct ReadOnly { } }
}
namespace Unity.Jobs { public interface IJob { void Execute(); } }
";

        public static string[] Run(DiagnosticAnalyzer analyzer, string source, string path = RuntimePath, string assemblyName = "SS3D.Systems")
        {
            var parse = new CSharpParseOptions(LanguageVersion.CSharp9);
            SyntaxTree[] trees =
            {
                CSharpSyntaxTree.ParseText(Stubs, parse, "Stubs/Stubs.cs"),
                CSharpSyntaxTree.ParseText(source, parse, path),
            };

            MetadataReference[] references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))
                .Split(System.IO.Path.PathSeparator)
                .Where(p => p.EndsWith(".dll", StringComparison.Ordinal))
                .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
                .ToArray();

            CSharpCompilation compilation = CSharpCompilation.Create(assemblyName, trees, references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

            Diagnostic[] errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
            Assert.True(errors.Length == 0, "Snippet doesn't compile:\n" + string.Join("\n", errors.Select(e => e.ToString())));

            ImmutableArray<Diagnostic> diagnostics = compilation
                .WithAnalyzers(ImmutableArray.Create(analyzer))
                .GetAnalyzerDiagnosticsAsync().Result;

            foreach (Diagnostic d in diagnostics)
            {
                Assert.Equal(DiagnosticSeverity.Error, d.Severity);
            }

            return diagnostics
                .OrderBy(d => d.Location.SourceSpan.Start)
                .Select(d => $"{d.Id}:{d.Location.GetLineSpan().StartLinePosition.Line + 1}")
                .ToArray();
        }
    }
}
