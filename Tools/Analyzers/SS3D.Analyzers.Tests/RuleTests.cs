using System.Linq;
using Xunit;

namespace SS3D.Analyzers.Tests
{
    public sealed class SubSystemNullPropagationTests
    {
        private static string[] Run(string body, string path = Harness.RuntimePath) =>
            Harness.Run(new SubSystemNullPropagationAnalyzer(), @"
using SS3D.Core;
class Tiles : ISubSystem { public void Refresh() { } }
class Sample
{
    void M()
    {
" + body + @"
    }
}", path);

        [Fact]
        public void FlagsNullPropagation() =>
            Assert.Equal(new[] { "SS3D0001:8" }, Run("SubSystems.Get<Tiles>()?.Refresh();"));

        [Fact]
        public void AllowsExplicitCheck() =>
            Assert.Empty(Run("Tiles t = SubSystems.Get<Tiles>(); if (t != null) { t.Refresh(); }"));

        [Fact]
        public void IgnoresOtherMethods() =>
            Assert.Empty(Run("Tiles t = null; t?.Refresh();"));

        [Fact]
        public void HonoursPragmaSuppression() =>
            Assert.Empty(Run("#pragma warning disable SS3D0001 // reason\nSubSystems.Get<Tiles>()?.Refresh();\n#pragma warning restore SS3D0001"));

        private const string RendererHides = @"
using UnityEngine;
namespace SS3D.Rendering.URP
{
    static class RendererHiding
    {
        static void Set(Renderer r, bool hidden) { r.forceRenderingOff = hidden; }
    }
}
namespace Game
{
    class Limb
    {
        void Sever(Renderer r, LineRenderer line) { r.forceRenderingOff = true; r.enabled = false; line.enabled = false; }
    }
}";

        [Fact]
        public void FlagsARendererHideOutsideRendererHiding() =>
            Assert.Equal(new[] { "SS3D0009:14", "SS3D0009:14", "SS3D0009:14" },
                Harness.Run(new SingleWriterAnalyzer(), RendererHides));

        private const string LivePlacements = @"
using UnityEngine;
namespace SS3D.Systems.Tile
{
    interface IConstructionService { bool TryPlaceItem(object so, Vector3 at, GameObject existingItem = null, object setup = null); }
}
namespace SS3D.Systems.Inventory.Items
{
    static class ItemLifecycle
    {
        static void Track(SS3D.Systems.Tile.IConstructionService c, GameObject item) { c.TryPlaceItem(null, default, item); }
    }
}
namespace Game
{
    class Drop
    {
        void Editor(SS3D.Systems.Tile.IConstructionService c) { c.TryPlaceItem(null, default); c.TryPlaceItem(null, default, null, null); c.TryPlaceItem(null, default, setup: null); }
        void Release(SS3D.Systems.Tile.IConstructionService c, GameObject item) { c.TryPlaceItem(null, default, item); c.TryPlaceItem(null, default, existingItem: item); }
    }
}";

        [Fact]
        public void FlagsALiveItemPutOnTheMapOutsideItemLifecycle() =>
            Assert.Equal(new[] { "SS3D0009:19", "SS3D0009:19" }, Harness.Run(new SingleWriterAnalyzer(), LivePlacements));

        [Fact]
        public void IgnoresTests() =>
            Assert.Empty(Run("SubSystems.Get<Tiles>()?.Refresh();", Harness.TestPath));
    }

    public sealed class AuthorityCheckTests
    {
        private static string[] Run(string members) =>
            Harness.Run(new AuthorityCheckAnalyzer(), @"
using FishNet.Object;
using SS3D.Attributes;
using UnityEngine;
class Sample : NetworkBehaviour
{
" + members + @"
}");

        [Fact]
        public void FlagsAnyCallerRpc() =>
            Assert.Equal(new[] { "SS3D0002:7" }, Run("[ServerRpc(RequireOwnership = false)] void CmdA() { }"));

        [Fact]
        public void FlagsPositionArgument() =>
            Assert.Equal(new[] { "SS3D0002:7" }, Run("[ServerRpc] void CmdA(Vector3 p) { }"));

        [Fact]
        public void FlagsGridPointArgument() =>
            Assert.Equal(new[] { "SS3D0002:7" }, Run("[ServerRpc] void CmdA(SS3D.Systems.Shuttles.GridPoint p) { }"));

        [Fact]
        public void FlagsNetworkBehaviourArrayArgument() =>
            Assert.Equal(new[] { "SS3D0002:7" }, Run("[ServerRpc] void CmdA(Sample[] targets) { }"));

        [Fact]
        public void AllowsOwnerOnlyRpcWithPlainArguments() =>
            Assert.Empty(Run("[ServerRpc] void CmdA(int x) { }"));

        [Fact]
        public void AllowsAnnotatedRpc() =>
            Assert.Empty(Run("[ServerRpc(RequireOwnership = false)] [AuthorityCheck(AuthorityKind.Admin, \"admin only\")] void CmdA(GameObject g) { }"));

        [Fact]
        public void IgnoresNonRpc() =>
            Assert.Empty(Run("void A(Vector3 p) { }"));
    }

    public sealed class FindObjectTests
    {
        private static string[] Run(string body, string path = Harness.RuntimePath, string assembly = "SS3D.Systems") =>
            Harness.Run(new FindObjectAnalyzer(), @"
using UnityEngine;
class Sample : MonoBehaviour
{
    void M()
    {
" + body + @"
    }
}", path, assembly);

        [Fact]
        public void FlagsUnqualifiedFind() =>
            Assert.Equal(new[] { "SS3D0003:7" }, Run("FindObjectOfType<Sample>();"));

        [Fact]
        public void FlagsQualifiedFindAndGameObjectFind() =>
            Assert.Equal(new[] { "SS3D0003:7", "SS3D0003:7" },
                Run("Object.FindAnyObjectByType<Sample>(); GameObject.Find(\"x\");"));

        [Fact]
        public void FlagsResourcesFindObjectsOfTypeAll() =>
            Assert.Equal(new[] { "SS3D0003:7" }, Run("Resources.FindObjectsOfTypeAll<Sample>();"));

        [Fact]
        public void IgnoresEditorFolder() =>
            Assert.Empty(Run("FindObjectOfType<Sample>();", Harness.EditorPath));

        [Fact]
        public void IgnoresEditorAssembly() =>
            Assert.Empty(Run("FindObjectOfType<Sample>();", "Assets/Scripts/SS3D/Systems/Vision/Tool.cs", "VisionEditor"));

        [Fact]
        public void IgnoresTestsAndExternal()
        {
            Assert.Empty(Run("FindObjectOfType<Sample>();", Harness.TestPath, "SS3D.Tests.EditMode"));
            Assert.Empty(Run("FindObjectOfType<Sample>();", Harness.ExternalPath, "External"));
        }

        [Fact]
        public void HonoursSuppressMessage() =>
            Assert.Empty(Harness.Run(new FindObjectAnalyzer(), @"
using UnityEngine;
class Sample : MonoBehaviour
{
    [System.Diagnostics.CodeAnalysis.SuppressMessage(""SS3D"", ""SS3D0003:Don't search the scene for objects"", Justification = ""reason"")]
    void M() { FindObjectOfType<Sample>(); }
}"));
    }

    public sealed class LegacyUiTests
    {
        private static string[] Run(string members, string path = Harness.RuntimePath) =>
            Harness.Run(new LegacyUiAnalyzer(), @"
using TMPro;
using UnityEngine;
using UnityEngine.UIElements;
class Sample : MonoBehaviour
{
" + members + @"
}", path);

        [Fact]
        public void FlagsTmpAndUguiTypes() =>
            Assert.Equal(new[] { "SS3D0004:7", "SS3D0004:8" },
                Run("TMP_Text _label;\nUnityEngine.UI.Image _image;"));

        [Fact]
        public void AllowsUiToolkit() =>
            Assert.Empty(Run("VisualElement _root;"));

        [Fact]
        public void IgnoresUsingDirectives() =>
            Assert.Empty(Run(""));

        [Fact]
        public void IgnoresEditorCode() =>
            Assert.Empty(Run("TMP_Text _label;", Harness.EditorPath));

        [Fact]
        public void HonoursTypeLevelSuppression() =>
            Assert.Empty(Harness.Run(new LegacyUiAnalyzer(), @"
using TMPro;
[System.Diagnostics.CodeAnalysis.SuppressMessage(""SS3D"", ""SS3D0004"", Justification = ""condemned surface"")]
class Sample : UnityEngine.MonoBehaviour
{
    TMP_Text _label;
    void M() { var t = GetComponent(); t.text = """"; }
    TMP_Text GetComponent() => _label;
}"));
    }

    public sealed class NamingTests
    {
        private static string[] Run(string members, string path = Harness.RuntimePath) =>
            Harness.Run(new NamingAnalyzer(), @"
using UnityEngine;
class Sample
{
" + members + @"
}", path);

        [Fact]
        public void PrivateInstanceFieldIsUnderscoreCamel()
        {
            Assert.Empty(Run("private int _count;"));
            Assert.Equal(new[] { "SS3D0005:5" }, Run("private int count;"));
            Assert.Equal(new[] { "SS3D0005:5" }, Run("private int m_Count;"));
        }

        [Fact]
        public void SerializedFieldsKeepTheirName() =>
            Assert.Empty(Run("[SerializeField] private int count;"));

        [Fact]
        public void PrivateStaticFieldIsPascal()
        {
            Assert.Empty(Run("private static readonly int Count = 1;"));
            Assert.Equal(new[] { "SS3D0005:5" }, Run("private static int _count;"));
            Assert.Equal(new[] { "SS3D0005:5" }, Run("private static int s_count;"));
        }

        [Fact]
        public void PrivateStaticBackingAPropertyMayBeUnderscoreCamel()
        {
            Assert.Empty(Run("private static int _count;\npublic static int Count => _count;"));
            Assert.Equal(new[] { "SS3D0005:5" }, Run("private static int s_Count;\npublic static int Count => s_Count;"));
            Assert.Equal(new[] { "SS3D0005:5" }, Run("private static int _count;\npublic static int Total => _count;"));
        }

        [Fact]
        public void PrivateConstIsPascal()
        {
            Assert.Empty(Run("private const int MaxCount = 1;"));
            Assert.Equal(new[] { "SS3D0005:5" }, Run("private const int MAX_COUNT = 1;"));
        }

        [Fact]
        public void EventsArePascalWithoutAPrefixRequirement()
        {
            Assert.Empty(Run("public event System.Action Changed;\npublic event System.Action OnOpened;"));
            Assert.Equal(new[] { "SS3D0005:5" }, Run("public event System.Action changed;"));
        }

        [Fact]
        public void ProtectedAndPublicFieldsAreOutOfScope() =>
            Assert.Empty(Run("protected int count;\npublic int value;\nprotected int _other;"));

        [Fact]
        public void TestsAreInScope() =>
            Assert.Equal(new[] { "SS3D0005:5" }, Run("private int count;", Harness.TestPath));

        [Fact]
        public void ExternalCodeIsOutOfScope() =>
            Assert.Empty(Run("private int count;", Harness.ExternalPath));
    }

    public sealed class PackagingTests
    {
        /// <summary>Unity 6000.3's csc is Roslyn 4.3 and silently skips an analyzer built against anything newer.</summary>
        [Fact]
        public void AnalyzerTargetsUnitysRoslyn()
        {
            System.Reflection.AssemblyName roslyn = typeof(NamingAnalyzer).Assembly.GetReferencedAssemblies()
                .Single(a => a.Name == "Microsoft.CodeAnalysis");
            Assert.Equal(new System.Version(4, 3, 0, 0), roslyn.Version);
        }
    }

    public sealed class BodyChannelTests
    {
        private static string[] Run(string members, string path = Harness.BodyPath) =>
            Harness.Run(new BodyChannelAnalyzer(), @"
using FishNet.Component.Animating;
using FishNet.Component.Transforming;
using FishNet.Object;
using FishNet.Object.Synchronizing;
class Sample : NetworkBehaviour
{
" + members + @"
}", path);

        [Fact]
        public void FlagsSyncVarAttribute() =>
            Assert.Equal(new[] { "SS3D0006:8" }, Run("[SyncVar(OnChange = \"X\")] private float _aim;"));

        [Fact]
        public void FlagsSyncObjectAttribute() =>
            Assert.Equal(new[] { "SS3D0006:8" }, Run("[SyncObject] private readonly SyncList<int> _list = new();"));

        [Fact]
        public void FlagsFishNet4SyncVarField() =>
            Assert.Equal(new[] { "SS3D0006:8" }, Run("private readonly SyncVar<float> _aim = new();"));

        [Fact]
        public void FlagsChannelComponents() =>
            Assert.Equal(new[] { "SS3D0006:8", "SS3D0006:9" },
                Run("private NetworkAnimator _animator;\nprivate System.Type T => typeof(NetworkTransform);"));

        [Fact]
        public void FlagsGetComponentOfAChannel() =>
            Assert.Equal(new[] { "SS3D0006:8" }, Run("private void Awake() => GetComponent<NetworkAnimator>();"));

        [Fact]
        public void FlagsAFullyQualifiedChannel() =>
            Assert.Equal(new[] { "SS3D0006:8" }, Run("private FishNet.Component.Transforming.NetworkTransform _root;"));

        [Fact]
        public void AllowsPlainFieldsAndRpcs() =>
            Assert.Empty(Run("private float _aim;\n[ServerRpc] private void CmdPose(float aim) { }"));

        [Fact]
        public void IgnoresOtherSystems() =>
            Assert.Empty(Run("[SyncVar] private float _stamina;\nprivate NetworkAnimator _animator;", Harness.RuntimePath));

        [Fact]
        public void IgnoresBodyEditorCode() =>
            Assert.Empty(Run("private NetworkTransform _bone;", Harness.BodyEditorPath));

        [Fact]
        public void HonoursTypeSuppressionOverItsAttributes() =>
            Assert.Empty(Harness.Run(new BodyChannelAnalyzer(), @"
using FishNet.Component.Transforming;
[System.Diagnostics.CodeAnalysis.SuppressMessage(""SS3D"", ""SS3D0006"", Justification = ""Phase 1"")]
[UnityEngine.RequireComponent(typeof(NetworkTransform))]
class Sample : UnityEngine.MonoBehaviour { }", Harness.BodyPath));

        [Fact]
        public void HonoursMemberSuppression() =>
            Assert.Empty(Run("[System.Diagnostics.CodeAnalysis.SuppressMessage(\"SS3D\", \"SS3D0006\", Justification = \"Phase 2\")]\n[SyncVar] private float _aim;"));
    }

    public sealed class FishNet3Tests
    {
        private static string[] Run(string members, string path = Harness.RuntimePath) =>
            Harness.Run(new FishNet3Analyzer(), @"
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Serializing;
class Sample : NetworkBehaviour
{
" + members + @"
}", path);

        [Fact]
        public void FlagsSyncVarAndSyncObjectAttributes() =>
            Assert.Equal(new[] { "SS3D0007:7", "SS3D0007:8" },
                Run("[SyncVar] private float _aim;\n[SyncObject] private readonly SyncList<int> _list = new();"));

        [Fact]
        public void FlagsObsoleteFishNetMembers() =>
            Assert.Equal(new[] { "SS3D0007:7" }, Run("private bool Server => IsServer;"));

        [Fact]
        public void AllowsTheirReplacements() =>
            Assert.Empty(Run("private bool Server => IsServerInitialized;"));

        [Fact]
        public void FlagsSyncVarUsedAsItsValue() =>
            Assert.Equal(new[] { "SS3D0007:8", "SS3D0007:9" }, Run(@"private readonly SyncVar<float> _aim = new(1f);
private bool Unset => _aim == null;
private string Text => $""{_aim}"";"));

        [Fact]
        public void AllowsValueAndOnChange() =>
            Assert.Empty(Run(@"private readonly SyncVar<float> _aim = new(1f);
private float Aim { get => _aim.Value; set => this._aim.Value = value; }
private void Awake() { _aim.OnChange += (a, b, s) => { }; }
private string Name => nameof(_aim);"));

        [Fact]
        public void FlagsPredictionV1Signatures() =>
            Assert.Equal(new[] { "SS3D0007:7" }, Run("[Replicate] private void Move(int data, bool asServer, bool replaying = false) { }"));

        [Fact]
        public void FlagsUsingOnPooledWriters() =>
            Assert.Equal(new[] { "SS3D0007:7", "SS3D0007:8" }, Run(@"private void A() { using PooledWriter w = WriterPool.Retrieve(); }
private void B() { using (PooledWriter w = WriterPool.Retrieve()) { } }"));

        [Fact]
        public void AppliesToTestsAndEditorCode()
        {
            Assert.Equal(new[] { "SS3D0007:7" }, Run("[SyncVar] private float _aim;", Harness.TestPath));
            Assert.Equal(new[] { "SS3D0007:7" }, Run("[SyncVar] private float _aim;", Harness.EditorPath));
        }

        [Fact]
        public void ExternalCodeIsOutOfScope() =>
            Assert.Empty(Run("[SyncVar] private float _aim;", Harness.ExternalPath));
    }

    public sealed class CoimbraPlayerLoopEventTests
    {
        private static string[] Run(string members, string path = Harness.RuntimePath, string assembly = "SS3D.Systems") =>
            Harness.Run(new CoimbraPlayerLoopEventAnalyzer(), @"
using Coimbra.Services.Events;
using Coimbra.Services.PlayerLoopEvents;
using UnityEngine;
class Sample : MonoBehaviour
{
" + members + @"
}", path, assembly);

        [Fact]
        public void FlagsAsyncLoopEventListenerAndHandler() =>
            Assert.Equal(new[] { "SS3D0008:7", "SS3D0008:8" },
                Run("void Awake() { PreLateUpdateEvent.AddListener(Draw); }\nvoid Draw(ref EventContext c, in PreLateUpdateEvent e) { }"));

        [Fact]
        public void FlagsFixedLoopEventAsTypeArgument() =>
            Assert.Equal(new[] { "SS3D0008:7" }, Run("System.Type _type = typeof(FirstFixedUpdateEvent);"));

        [Fact]
        public void AllowsMonoBehaviourListenerEvents() =>
            Assert.Empty(Run("void Awake() { LateUpdateEvent.AddListener(Draw); }\nvoid Draw(ref EventContext c, in LateUpdateEvent e) { }"));

        [Fact]
        public void IgnoresEditorAndTests()
        {
            Assert.Empty(Run("System.Type _type = typeof(PreLateUpdateEvent);", Harness.EditorPath));
            Assert.Empty(Run("System.Type _type = typeof(PreLateUpdateEvent);", Harness.TestPath, "SS3D.Tests.EditMode"));
        }
    }

    public sealed class ReagentIdTests
    {
        private static string[] Run(string members, string path = Harness.RuntimePath, string assembly = "SS3D.Systems") =>
            Harness.Run(new ReagentIdAnalyzer(), @"
using SS3D.Systems.Substances;
using UnityEngine;
class Sample : MonoBehaviour
{
" + members + @"
}", path, assembly);

        [Fact]
        public void FlagsALiteralAndAField() =>
            Assert.Equal(new[] { "SS3D0010:6", "SS3D0010:7" }, Run(
                "void Pour(SubstanceContainer c) { c.Add(\"water\", 5f); }\nvoid Fill(SubstanceContainer c) { c.Add(_id, 5f); }\n[SerializeField] private string _id;"));

        [Fact]
        public void FlagsAConstructor() =>
            Assert.Equal(new[] { "SS3D0010:6" }, Run("object Make() => new SubstanceContainer(\"water\");"));

        [Fact]
        public void AllowsTheIndex() =>
            Assert.Empty(Run("void Pour(SubstanceContainer c, ushort water) { c.Add(water, 5f); }"));

        [Fact]
        public void AllowsPassingOnItsOwnReagentId() =>
            Assert.Empty(Run("float Pour(SubstanceContainer c, string reagentId) => c.Add(reagentId, 5f);"));

        [Fact]
        public void AllowsABoundaryMemberOrType()
        {
            Assert.Empty(Run("[ReagentIdBoundary(\"load\")] void Load(SubstanceContainer c) { System.Action a = () => c.Add(\"water\", 5f); }"));
            Assert.Empty(Run("[ReagentIdBoundary(\"load\")] float Water => new SubstanceContainer().Add(\"water\", 5f);"));
            Assert.Empty(Harness.Run(new ReagentIdAnalyzer(), @"
using SS3D.Systems.Substances;
[ReagentIdBoundary(""save"")]
class Save { class Row { float Load(SubstanceContainer c) => c.Add(""water"", 5f); } }"));
        }

        [Fact]
        public void IgnoresEditorAndTests()
        {
            Assert.Empty(Run("void Pour(SubstanceContainer c) { c.Add(\"water\", 5f); }", Harness.EditorPath));
            Assert.Empty(Run("void Pour(SubstanceContainer c) { c.Add(\"water\", 5f); }", Harness.TestPath, "SS3D.Tests.EditMode"));
        }
    }

    public sealed class SingleWriterTests
    {
        private const string Owned = @"
using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
namespace Game
{
    class Holder
    {
        [SingleWriter(""Game.Applier"")] public int Applied;
        [SingleWriter(""Game.Applier"")] public List<int> Items { get; } = new List<int>();
        [SingleWriter(""Game.Applier"")] public readonly SyncVar<int> Synced = new SyncVar<int>();
        [SingleWriter(""Game.Applier"")] public void SetHolder(int value) { Applied = value; }
        public void Own() { Applied = 1; Synced.Value = 2; }
    }
";

        private static string[] Run(string writer, string path = Harness.RuntimePath) =>
            Harness.Run(new SingleWriterAnalyzer(), Owned + writer + @"
}", path);

        [Fact]
        public void AllowsTheOwnerAndTheDeclaringType() =>
            Assert.Empty(Run(@"
    class Applier
    {
        void M(Holder h) { h.Applied = 3; h.Applied++; h.Items.Add(1); h.Synced.Value = 4; h.SetHolder(5); Nested.Go(h); }
        static class Nested { public static void Go(Holder h) { h.Applied += 1; } }
    }"));

        [Fact]
        public void FlagsEveryOtherWrite() =>
            Assert.Equal(new[] { "SS3D0009:20", "SS3D0009:21", "SS3D0009:22", "SS3D0009:23", "SS3D0009:24", "SS3D0009:25" }, Run(@"
    class Intruder
    {
        void M(Holder h)
        {
            h.Applied = 3;
            h.Applied++;
            h.Items.Add(1);
            h.Synced.Value = 4;
            h.SetHolder(5);
            System.Threading.Interlocked.Exchange(ref h.Applied, 6);
        }
    }"));

        [Fact]
        public void AllowsReads() =>
            Assert.Empty(Run(@"
    class Reader
    {
        int M(Holder h) { foreach (int i in h.Items) { } return h.Applied + h.Synced.Value + h.Items.Count; }
    }"));

        private const string Elements = @"
using SS3D.Attributes;
namespace Game
{
    interface IStock { [SingleWriter(""Game.Ledger"")] float Take(int site); }
    class Mix
    {
        [SingleWriter(""Game.Solver"")] public float[] Moles = new float[4];
    }
    class Stock : IStock { public float Take(int site) => site; float Self() => Take(2); }
    class Ledger { float M(IStock s, Stock t, Mix m) { return s.Take(0) + t.Take(0) + m.Moles[0]; } }
    class Solver { void M(Mix m) { m.Moles[1] = 2f; m.Moles[2] += 1f; } }
    class Intruder
    {
        float M(IStock s, Stock t, Mix m)
        {
            m.Moles[0] = 1f;
            m.Moles[1] += 1f;
            m.Moles[2]++;
            return s.Take(1) + t.Take(1) + m.Moles[3];
        }
    }
}";

        // Matter model Decision 81 (2): an element write through a marked array is a write, and an interface member's mark
        // reaches every call through the interface and on a type that implements it.
        [Fact]
        public void FlagsElementWrites_AndCallsThroughAMarkedInterface() =>
            Assert.Equal(new[] { "SS3D0009:17", "SS3D0009:18", "SS3D0009:19", "SS3D0009:20", "SS3D0009:20" },
                Harness.Run(new SingleWriterAnalyzer(), Elements));

        private const string Reservoirs = @"
using System.Collections.Generic;
using SS3D.Attributes;
using Unity.Collections;
namespace SS3D.Systems.Sample
{
    [MatterState] public struct Mix { public float Litres; public void Add(float l) { Litres += l; } }
    [MatterReservoir]
    public sealed class Store
    {
        private readonly List<Mix> _mixes = new();
        private NativeArray<Mix> _cells;
        private float _flag;
        public NativeArray<Mix> Cells => _cells;
        public NativeArray<Mix>.ReadOnly Read => _cells.AsReadOnly();
        [SingleWriter(""SS3D.Systems.Sample.Solver"")] public NativeArray<Mix> Writable => _cells;
        public void Pour(Mix mix) { _mixes.Add(mix); }
        public void Flag() { _flag = 1f; }
        public void Launder() { Spill(); }
        [SingleWriter(""SS3D.Systems.Sample.Solver"")] public void Step() { Spill(); }
        private void Spill() { _cells[0] = default; }
        internal void Grow(int i) { Mix m = _cells[i]; m.Add(1f); _cells[i] = m; }
        public float Total() { Mirror(); return _mixes.Count; }
        [MatterCopy(""the synced list's mirror"")] private void Mirror() { _mixes.Clear(); }
    }
    public sealed class Stash { private Mix _mine; [MatterCopy(""the view's copy"")] private Mix _shown; }
    public struct Job : Unity.Jobs.IJob { public NativeArray<Mix> Cells; public void Execute() { } }
}";

        // Matter model Decision 81 (1): a mix outside a reservoir, a writable view handed out, an unmarked mutator (directly or
        // through a helper of its own type) are flagged; a read-only view, marked members, a stated copy and a job are not.
        [Fact]
        public void FlagsMatterOutsideAReservoir_AWritableView_AndAnUnmarkedMutator() =>
            Assert.Equal(new[] { "SS3D0011:14", "SS3D0011:17", "SS3D0011:19", "SS3D0011:22", "SS3D0011:26" },
                Harness.Run(new MatterReservoirAnalyzer(), Reservoirs).OrderBy(d => int.Parse(d.Split(':')[1])).ToArray());

        [Fact]
        public void LeavesTestsAlone() =>
            Assert.Empty(Harness.Run(new MatterReservoirAnalyzer(), Reservoirs, Harness.TestPath));

        private const string Despawns = @"
using SS3D.Systems.Inventory.Items;
using UnityEngine;
namespace SS3D.Systems.Inventory.Items
{
    static class ItemLifecycle
    {
        static void ServerDelete(Item item) { item.ServerManager.Despawn(item.gameObject); }
    }
}
namespace Game
{
    class Raw
    {
        void M(Item item, PowerCell cell, GameObject other)
        {
            item.ServerManager.Despawn(item.gameObject);
            item.ServerManager.Despawn(cell.NetworkObject);
            item.ServerManager.Despawn(item.GameObject);
            cell.Despawn();
            item.ServerManager.Despawn(other);
        }
    }
}";

        [Fact]
        public void FlagsAnItemDespawnOutsideItemLifecycle() =>
            Assert.Equal(new[] { "SS3D0009:17", "SS3D0009:18", "SS3D0009:19", "SS3D0009:20" },
                Harness.Run(new SingleWriterAnalyzer(), Despawns));

        private const string TransformSync = @"
using FishNet.Component.Transforming;
namespace SS3D.Systems.Inventory.Items
{
    static class ItemPlacementApplier
    {
        static void Sync(NetworkTransform t) { t.SetSynchronizePosition(true); t.SetSynchronizeRotation(true); }
    }
}
namespace Game
{
    class Raw
    {
        void M(NetworkTransform t) { t.SetSynchronizePosition(false); t.SetSynchronizeRotation(false); }
    }
}";

        [Fact]
        public void FlagsANetworkTransformSyncToggleOutsideTheApplier() =>
            Assert.Equal(new[] { "SS3D0009:14", "SS3D0009:14" }, Harness.Run(new SingleWriterAnalyzer(), TransformSync));

        [Fact]
        public void IgnoresTests() =>
            Assert.Empty(Run(@"
    class Fixture
    {
        void M(Holder h) { h.Applied = 3; }
    }", Harness.TestPath));

        [Fact]
        public void HonoursPragmaSuppression() =>
            Assert.Empty(Run(@"
    class Intruder
    {
#pragma warning disable SS3D0009 // reason
        void M(Holder h) { h.Applied = 3; }
#pragma warning restore SS3D0009
    }"));
    }

    public sealed class SingleWriterBodyStateTests
    {
        private const string BodyState = @"
using UnityEngine;
namespace SS3D.Systems.Entities.Humanoid.Body
{
    class BodyPhysics { void Owner(Rigidbody b, BoxCollider c) { b.isKinematic = true; c.enabled = false; } }
    class BodyLight { void Owner(Light l) { l.enabled = false; } }
    class BodyAnimator { void Owner(Animator a) { a.enabled = false; a.SetLayerWeight(3, 1f); } }
}
namespace SS3D.Systems.Entities.Humanoid
{
    class CharacterControllerOwnership { void Owner(CharacterController c) { c.enabled = false; } }
    class Ragdoll
    {
        void M(CharacterController c, Animator a) { c.enabled = false; a.enabled = false; a.SetLayerWeight(3, 1f); }
        void M(Rigidbody b) { b.isKinematic = true; }
        void M(BoxCollider c) { c.enabled = false; }
    }
}
namespace SS3D.Systems.Health
{
    class HelmetLightVisuals { void M(Light l) { l.enabled = false; } }
}
namespace SS3D.Systems.Inventory.Items.Generic
{
    class HandheldLightVisuals { void M(Light l) { l.enabled = false; } }
}
namespace SS3D.Systems.Combat
{
    class StunBatonVisuals { void M(Light l) { l.enabled = false; } }
}
namespace Game
{
    class NewFeature
    {
        void M(Rigidbody b, Animator a) { b.isKinematic = true; a.enabled = false; a.SetLayerWeight(3, 1f); }
        void Furniture(BoxCollider c, CharacterController own, Light l, Behaviour other) { c.enabled = false; own.enabled = false; l.enabled = false; other.enabled = false; }
    }
}";

        // A body's bones, colliders and lights have one owner each; a lamp or a machine that is no body switches its own.
        [Fact]
        public void FlagsBodyStateWritesOutsideTheirWriters() =>
            Assert.Equal(new[] { "SS3D0009:14", "SS3D0009:14", "SS3D0009:14", "SS3D0009:15", "SS3D0009:16", "SS3D0009:21", "SS3D0009:25", "SS3D0009:29", "SS3D0009:35", "SS3D0009:35", "SS3D0009:35" },
                Harness.Run(new SingleWriterAnalyzer(), BodyState));
    }

    public sealed class QolAttributeTests
    {
        private const string Guards = @"
using FishNet.Object;
namespace Game
{
    class Door : NetworkBehaviour
    {
        [Server] void Open() { }
        [Client(RequireOwnership = true)] void Show() { }
        [ServerRpc] void CmdOpen() { }
        void Close() { if (!IsServerInitialized) return; }
    }
}";

        [Fact]
        public void FlagsServerAndClientAttributes() =>
            Assert.Equal(new[] { "SS3D0012:7", "SS3D0012:8" }, Harness.Run(new QolAttributeAnalyzer(), Guards));

        [Fact]
        public void HonoursAFileWidePragma() =>
            Assert.Empty(Harness.Run(new QolAttributeAnalyzer(), "#pragma warning disable SS3D0012 // grandfathered\n" + Guards));

        [Fact]
        public void IgnoresCodeOutsideSS3D() =>
            Assert.Empty(Harness.Run(new QolAttributeAnalyzer(), Guards, Harness.ExternalPath));

        [Fact]
        public void FlagsFullyQualifiedAttributes() =>
            Assert.Equal(new[] { "SS3D0012:6", "SS3D0012:7" }, Harness.Run(new QolAttributeAnalyzer(), @"
namespace Game
{
    class Door : FishNet.Object.NetworkBehaviour
    {
        [FishNet.Object.Server] void Open() { }
        [FishNet.Object.ClientAttribute] void Show() { }
    }
}"));
    }

    public sealed class MutableStaticTests
    {
        private const string Statics = @"
using System;
using System.Collections.Generic;
namespace Game
{
    class Cache
    {
        private const int Max = 3;
        private static readonly List<int> Table = new List<int>();
        private static int _count;
        public static Cache Instance { get; private set; }
        public static Cache Shared { get; } = new Cache();
        public static int Computed => _count;
        public static event Action Changed;
        public static event Action Explicit { add { } remove { } }
        private int _mine;
    }
}";

        [Fact]
        public void FlagsMutableStaticFieldsPropertiesAndEvents() =>
            Assert.Equal(new[] { "SS3D0013:10", "SS3D0013:11", "SS3D0013:14" }, Harness.Run(new MutableStaticAnalyzer(), Statics));

        [Fact]
        public void IgnoresEditorCodeAndTests()
        {
            Assert.Empty(Harness.Run(new MutableStaticAnalyzer(), Statics, Harness.EditorPath));
            Assert.Empty(Harness.Run(new MutableStaticAnalyzer(), Statics, Harness.TestPath));
        }

        [Fact]
        public void HonoursAFileWidePragma() =>
            Assert.Empty(Harness.Run(new MutableStaticAnalyzer(), "#pragma warning disable SS3D0013 // grandfathered\n" + Statics));

        [Fact]
        public void AcceptsStaticsThatDeclareAScope() =>
            Assert.Equal(new[] { "SS3D0013:11" }, Harness.Run(new MutableStaticAnalyzer(), @"
using System;
using SS3D.Attributes;
namespace Game
{
    class Cache
    {
        [SessionScoped] private static int _count;
        [ProcessScoped(""settings"")] public static Cache Instance { get; private set; }
        [RoundScoped] public static event Action Changed;
        private static int _undeclared;
    }
}"));
    }

    public sealed class StaticCollectionTests
    {
        private const string Collections = @"
using System.Collections.Generic;
using SS3D.Attributes;
namespace Game
{
    class Registry
    {
        private static readonly List<int> Table = new List<int> { 1 };
        private static readonly Dictionary<int, string> Names = new Dictionary<int, string>();
        private static readonly int[] Slots = new int[4];
        [RoundScoped] private static readonly List<int> Declared = new List<int>();
        private readonly List<int> _instance = new List<int>();
        static Registry() { Table.Add(2); Names[1] = ""one""; }
        public static void Register(int id)
        {
            Table.Add(id);
            Names[id] = ""x"";
            Slots[0] = id;
            Declared.Add(id);
            int count = Table.Count;
            Names.TryGetValue(id, out _);
        }
        [SessionReset(StateScope.Round, ResetExpect.Clears)]
        private static int Reset() { Table.Clear(); return 0; }
    }
}";

        [Fact]
        public void FlagsMutationsOutsideTheInitializer() =>
            Assert.Equal(new[] { "SS3D0015:16", "SS3D0015:17" },
                Harness.Run(new StaticCollectionAnalyzer(), Collections));

        [Fact]
        public void IgnoresEditorCodeAndTests()
        {
            Assert.Empty(Harness.Run(new StaticCollectionAnalyzer(), Collections, Harness.EditorPath));
            Assert.Empty(Harness.Run(new StaticCollectionAnalyzer(), Collections, Harness.TestPath));
        }

        [Fact]
        public void FlagsAMutationFromAnotherType() =>
            Assert.Equal(new[] { "SS3D0015:6" }, Harness.Run(new StaticCollectionAnalyzer(), @"
using System.Collections.Generic;
namespace Game
{
    static class Table { public static readonly HashSet<int> Ids = new HashSet<int>(); }
    static class Other { public static void Note(int id) => Table.Ids.Add(id); }
}"));
    }

    public sealed class StaticCellKeyTests
    {
        private const string Registries = @"
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Systems.Tile;
using UnityEngine;
namespace Game
{
    class Registry
    {
        [RoundScoped] private static readonly Dictionary<Vector2Int, int> Bare = new Dictionary<Vector2Int, int>();
        private static readonly Dictionary<Vector3Int, int> Bare3 = new Dictionary<Vector3Int, int>();
        private static readonly Dictionary<TileCoord, int> Tiles = new Dictionary<TileCoord, int>();
        private static readonly Dictionary<(TileCoord, int), int> Layers = new Dictionary<(TileCoord, int), int>();
        private static readonly HashSet<Vector2Int> BareSet = new HashSet<Vector2Int>();
        public static Dictionary<Vector2Int, int> Shared { get; } = new Dictionary<Vector2Int, int>();
        [NotTileKeyed(""half-tile squares"")] private static readonly Dictionary<Vector2Int, int> Squares = new Dictionary<Vector2Int, int>();
        private static readonly HashSet<TileCoord> TileSet = new HashSet<TileCoord>();
        private static readonly Dictionary<int, Vector2Int> CellOf = new Dictionary<int, Vector2Int>();
        private static readonly List<Vector2Int> Scratch = new List<Vector2Int>();
        private readonly Dictionary<Vector2Int, int> _owned = new Dictionary<Vector2Int, int>();
    }
}";

        [Fact]
        public void FlagsStaticRegistriesKeyedByACell() =>
            Assert.Equal(new[] { "SS3D0017:10", "SS3D0017:11", "SS3D0017:12", "SS3D0017:13", "SS3D0017:14", "SS3D0017:15" },
                Harness.Run(new StaticCellKeyAnalyzer(), Registries));

        [Fact]
        public void IgnoresEditorCodeAndTests()
        {
            Assert.Empty(Harness.Run(new StaticCellKeyAnalyzer(), Registries, Harness.EditorPath));
            Assert.Empty(Harness.Run(new StaticCellKeyAnalyzer(), Registries, Harness.TestPath));
        }
    }

    public sealed class ReadBeforeStartTests
    {
        private const string Subsystem = @"
using SS3D.Core.Behaviours;
namespace Game
{
    class Loader { public int Count; }
    class TileSystem : SubSystem
    {
        private Loader _loader;
        private int _early;
        private int _private;
        public int Ready { get; private set; }
        protected override void OnAwake() { _early = 1; }
        protected override void OnStart()
        {
            _loader = new Loader();
            Ready = 1;
            _private = 2;
        }
        public int Count => _loader.Count;
        public bool IsReady() => Ready > 0 && _early > 0;
        private int Hidden() => _private;
    }
}";

        [Fact]
        public void FlagsStartWritesThatPublicMembersRead() =>
            Assert.Equal(new[] { "SS3D0016:15", "SS3D0016:16" }, Harness.Run(new ReadBeforeStartAnalyzer(), Subsystem));

        [Fact]
        public void IgnoresTypesThatAreNotSubsystems() =>
            Assert.Empty(Harness.Run(new ReadBeforeStartAnalyzer(), Subsystem.Replace("class TileSystem : SubSystem",
                "class TileSystem : UnityEngine.MonoBehaviour").Replace("protected override", "protected")));

        [Fact]
        public void IgnoresEditorCode() =>
            Assert.Empty(Harness.Run(new ReadBeforeStartAnalyzer(), Subsystem, Harness.EditorPath));

        [Fact]
        public void FollowsPrivateHelpersTheStartCalls() =>
            Assert.Equal(new[] { "SS3D0016:13" }, Harness.Run(new ReadBeforeStartAnalyzer(), @"
using SS3D.Core.Behaviours;
namespace Game
{
    class Map { }
    class TileSystem : NetworkSubSystem
    {
        private Map _map;
        protected override void OnStart() => Setup();
        private void Setup() => CreateMap();
        private void CreateMap()
        {
            _map = new Map();
        }
        public Map CurrentMap => _map;
    }
}"));
    }

    public sealed class UiStyleLiteralTests
    {
        private const string Styles = @"
using UnityEngine;
using UnityEngine.UIElements;
namespace Game
{
    class View
    {
        void Paint(VisualElement e)
        {
            e.style.color = new Color(1f, 0f, 0f);
            e.style.backgroundColor = new StyleColor(StyleKeyword.Null);
            e.style.borderTopColor = StyleKeyword.Null;
            e.style.fontSize = 14f;
            e.style.width = 20f;
            var tint = new Color32(1, 2, 3, 4);
        }
    }
}";

        [Fact]
        public void FlagsColourAndFontSizeWritesAnywhere_AndColourLiteralsInUiCode() =>
            Assert.Equal(new[] { "SS3D0014:10", "SS3D0014:10", "SS3D0014:13", "SS3D0014:15" },
                Harness.Run(new UiStyleLiteralAnalyzer(), Styles, Harness.UiPath));

        [Fact]
        public void LeavesGameplayColoursOutsideUiCodeAlone() =>
            Assert.Equal(new[] { "SS3D0014:10", "SS3D0014:13" }, Harness.Run(new UiStyleLiteralAnalyzer(), Styles));

        [Fact]
        public void IgnoresEditorCode() =>
            Assert.Empty(Harness.Run(new UiStyleLiteralAnalyzer(), Styles, "Assets/Scripts/SS3D/UI/Editor/Sample.cs"));

        [Fact]
        public void HonoursAFileWidePragma() =>
            Assert.Empty(Harness.Run(new UiStyleLiteralAnalyzer(), "#pragma warning disable SS3D0014 // grandfathered\n" + Styles, Harness.UiPath));
    }

    public sealed class ScreenPointTests
    {
        private static string Source(string type) => @"
using UnityEngine;
namespace SS3D.Systems.Inputs
{
    class " + type + @"
    {
        Vector3 Call(Camera camera) => camera.WorldToScreenPoint(default);
        System.Func<Vector3, Vector3> Handed(Camera camera) => camera.WorldToScreenPoint;
        Vector3 Viewport(Camera camera) => camera.WorldToViewportPoint(default);
    }
}";

        [Fact]
        public void FlagsACallAndAMethodGroup_NotTheViewport() =>
            Assert.Equal(new[] { "SS3D0018:7", "SS3D0018:8" }, Harness.Run(new ScreenPointAnalyzer(), Source("Ring")));

        [Fact]
        public void LetsTheProjectorProject() =>
            Assert.Empty(Harness.Run(new ScreenPointAnalyzer(), Source("ScreenProjector")));

        [Fact]
        public void IgnoresEditorCodeAndTests()
        {
            Assert.Empty(Harness.Run(new ScreenPointAnalyzer(), Source("Ring"), Harness.EditorPath));
            Assert.Empty(Harness.Run(new ScreenPointAnalyzer(), Source("Ring"), Harness.TestPath, "SS3D.Tests.PlayMode"));
        }
    }
}
