#!/usr/bin/env python3
"""growth_check.py fails a PR only for counts its merge raises, measured against develop.

    python3 -I -B Tools/ci/test_growth_check.py
"""
import importlib.util
import subprocess
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("growth_check", HERE / "growth_check.py")
growth_check = importlib.util.module_from_spec(spec)
spec.loader.exec_module(growth_check)

RUNTIME = "Assets/Scripts/SS3D/Systems/Sample.cs"
EDITOR = "Assets/Scripts/SS3D/Systems/Editor/Sample.cs"
UI = "Assets/Scripts/SS3D/UI/Lobby/Sample.cs"
USS = "Assets/Content/Systems/UI/Lobby/Lobby.uss"
TOKENS = "Assets/Content/Systems/UI/Tokens/ui-tokens.uss"


def counts(path, source):
    return {name: per_key.get(path, per_key.get("*", 0)) for name, per_key in growth_check.measure({path: source}).items()}


class QolTests(unittest.TestCase):
    def test_counts_server_and_client_but_not_rpcs_or_comments(self):
        source = """
class Door : NetworkBehaviour
{
    [Server] void Open() { }
    [Client(RequireOwnership = true)] void Show() { }
    [ServerRpc(RequireOwnership = false)] void CmdOpen() { }
    [Server, System.Obsolete] void Old() { }
    // [Server] is compiled out of builds; /// <c>[Client]</c> too
    void Close() { Log("[Server] said no"); }
}"""
        self.assertEqual(counts(RUNTIME, source)["qol"], 3)


class StaticsTests(unittest.TestCase):
    SOURCE = """
class Cache
{
    private const int Max = 3;
    private static readonly List<int> Table = new();
    private static int _count;
    private static Dictionary<string, (int A, string B)> _byName = new();
    public static Cache Instance { get; private set; }
    public static Cache Shared { get; } = new Cache();
    public static int Computed => _count;
    public static event Action Changed;
    public static event Action Explicit { add { } remove { } }
    public static List<T> Rank<T>(IEnumerable<T> items,
        int limit) => null;
    public static bool operator ==(Cache a, Cache b) => true;
    private int _mine;
}"""

    def test_counts_mutable_fields_auto_properties_with_setters_and_field_like_events(self):
        self.assertEqual(counts(RUNTIME, self.SOURCE)["statics"], 4)

    def test_ignores_editor_code(self):
        self.assertEqual(counts(EDITOR, self.SOURCE)["statics"], 0)


class ScopeTests(unittest.TestCase):
    def test_statics_that_declare_a_scope_are_not_counted(self):
        source = """
class Cache
{
    [SessionScoped] private static int _count;
    [ProcessScoped("settings")]
    public static Cache Instance { get; private set; }
    [RoundScoped, System.NonSerialized]
    public static event Action Changed;
    private static int _undeclared;
}"""
        self.assertEqual(counts(RUNTIME, source)["statics"], 1)

    def test_static_collections_count_changes_but_not_clear_or_declared_ones(self):
        source = """
static class Registry
{
    private static readonly List<int> Table = new();
    private static readonly Dictionary<int, string> Names = new();
    private static readonly CellMap<int> Cells = new();
    [RoundScoped] private static readonly HashSet<int> Declared = new();
    private static readonly int[] Slots = new int[4];
    public static void Register(int id)
    {
        Table.Add(id);
        Registry.Table.Remove(id);
        Names[id] = "x";
        Cells.Remove(default);
        Declared.Add(id);
        Slots[0] = id;
        int n = Table.Count;
        if (Names[id] == "x") { }
    }
    private static int Reset() { Table.Clear(); return 0; }
}"""
        self.assertEqual(counts(RUNTIME, source)["static-collections"], 4)
        self.assertEqual(counts(EDITOR, source)["static-collections"], 0)

    def test_start_writes_count_assignments_in_a_subsystem_start(self):
        source = """
public sealed class TileSubSystem : NetworkSubSystem
{
    protected override void OnStart()
    {
        base.OnStart();
        _loader = GetComponent<Loader>();
        Ready = true;
        if (_loader == null) { _count += 1; }
        Setup();
    }
    private void Other() { _x = 1; }
}"""
        self.assertEqual(counts(RUNTIME, source)["start-writes"], 3)
        self.assertEqual(counts(RUNTIME, source.replace(": NetworkSubSystem", ": MonoBehaviour"))["start-writes"], 0)

    def test_process_scoped_and_clears_are_totals(self):
        source = """
[ProcessScoped("settings")] class A { }
class B { [SS3D.Attributes.ProcessScoped("cache")] static int _x;
  [SessionReset(StateScope.Round, ResetExpect.Clears)] static int R() => 0;
  ResetExpect ISessionScoped.Expect => ResetExpect.Clears; }"""
        measured = growth_check.measure({RUNTIME: source})
        self.assertEqual(measured["process-scoped"], {"*": 2})
        self.assertEqual(measured["clears-resets"], {"*": 2})


class UiTests(unittest.TestCase):
    SOURCE = """
void Paint(VisualElement e)
{
    e.style.color = new Color(1f, 0f, 0f);
    e.style.backgroundColor = new StyleColor(StyleKeyword.Null);
    e.style.fontSize = 14;
    e.style.width = 20;
    Color fill = new(0f, 0f, 0f, 0.9f);
}"""

    def test_counts_style_writes_everywhere_and_colour_literals_in_ui_code(self):
        self.assertEqual(counts(UI, self.SOURCE)["ui-cs"], 4)
        self.assertEqual(counts(RUNTIME, self.SOURCE)["ui-cs"], 2)

    def test_uss_literals_outside_tokens(self):
        uss = """
/* #fff in a comment */
#close-button { color: #ffcc00; background-color: rgba(0, 0, 0, 0.5); font-size: 13.6px; }
.title { font-size: var(--ui-type-title); --lobby-accent: #123456; border-color: var(--ui-line); }
"""
        found = counts(USS, uss)
        self.assertEqual((found["uss-colour"], found["uss-font-size"], found["uss-token"]), (3, 1, 1))
        self.assertEqual(counts(TOKENS, uss)["uss-colour"], 0)


class ContentTests(unittest.TestCase):
    def test_item_recipes_count_the_item_prefabs_a_saving_editor_script_names(self):
        source = """
const string Gun = "Assets/Content/WorldObjects/Items/Weapons/Gun.prefab";
const string Ammo = "Assets/Content/WorldObjects/Items/Weapons/Ammo.prefab";
void Build() { PrefabUtility.SaveAsPrefabAsset(root, Gun); }"""
        self.assertEqual(counts(EDITOR, source)["item-recipes"], 2)
        self.assertEqual(counts(EDITOR, source.replace("SaveAsPrefabAsset", "LoadPrefabContents"))["item-recipes"], 0)
        self.assertEqual(counts(RUNTIME, source)["item-recipes"], 0)

    def test_interaction_names_are_a_total(self):
        source = """
class A : IInteraction { public string GetGenericName() => "Pickup"; }
abstract class B { public abstract string GetGenericName(); }
class C : B { public override string GetGenericName() { return "Wrap"; } }"""
        measured = growth_check.measure({RUNTIME: source, "Assets/Scripts/SS3D/Systems/Other.cs": source})
        self.assertEqual(measured["interaction-names"], {"*": 4})


class GrowthTests(unittest.TestCase):
    def test_only_rises_are_reported(self):
        base = {"qol": {"a.cs": 3, "b.cs": 2}, "interaction-names": {"*": 10}}
        head = {"qol": {"a.cs": 2, "b.cs": 3, "c.cs": 1}, "interaction-names": {"*": 10}}
        self.assertEqual(growth_check.grown(base, head), [("qol", "b.cs", 2, 3), ("qol", "c.cs", 0, 1)])

    def test_a_moved_file_is_compared_with_its_old_path(self):
        base = {"qol": {"old/a.cs": 3}}
        head = {"qol": {"new/a.cs": 3, "new/b.cs": 1}}
        self.assertEqual(growth_check.grown(base, head, {"new/a.cs": "old/a.cs"}), [("qol", "new/b.cs", 0, 1)])
        self.assertEqual(growth_check.grown(base, head), [("qol", "new/a.cs", 0, 3), ("qol", "new/b.cs", 0, 1)])

    def test_reads_git_renames(self):
        with tempfile.TemporaryDirectory() as repo:
            def git(*args):
                subprocess.run(["git", "-C", repo, *args], check=True, capture_output=True)

            git("init", "-q")
            git("config", "user.email", "test@example.invalid")
            git("config", "user.name", "test")
            path = Path(repo, RUNTIME)
            path.parent.mkdir(parents=True)
            path.write_text("class A { [Server] void M() { } [Server] void N() { } }\n" + "// filler\n" * 20)
            git("add", ".")
            git("commit", "-q", "-m", "base")
            moved = RUNTIME.replace(".cs", "Moved.cs")
            git("mv", RUNTIME, moved)
            git("commit", "-q", "-m", "head")
            renames = growth_check.read_renames(repo, "HEAD^1", "HEAD")
            self.assertEqual(renames, {moved: RUNTIME})
            base = growth_check.measure(growth_check.read_files(repo, "HEAD^1"))
            head = growth_check.measure(growth_check.read_files(repo, "HEAD"))
            self.assertEqual(growth_check.grown(base, head, renames), [])

    def test_compares_two_git_trees(self):
        with tempfile.TemporaryDirectory() as repo:
            def git(*args):
                subprocess.run(["git", "-C", repo, *args], check=True, capture_output=True)

            git("init", "-q")
            git("config", "user.email", "test@example.invalid")
            git("config", "user.name", "test")
            path = Path(repo, RUNTIME)
            path.parent.mkdir(parents=True)
            path.write_text("class A { [Server] void M() { } }\n")
            git("add", ".")
            git("commit", "-q", "-m", "base")
            path.write_text("class A { [Server] void M() { } [Server] void N() { } }\n")
            git("commit", "-q", "-am", "head")
            base = growth_check.measure(growth_check.read_files(repo, "HEAD^1"))
            head = growth_check.measure(growth_check.read_files(repo, "HEAD"))
            self.assertEqual(growth_check.grown(base, head), [("qol", RUNTIME, 1, 2)])


if __name__ == "__main__":
    unittest.main()
