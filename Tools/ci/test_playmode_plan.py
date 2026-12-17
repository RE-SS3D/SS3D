#!/usr/bin/env python3
"""playmode_plan.py runs PlayMode only for PRs that change what crosses the wire, and only the fixtures they reach.

    python3 -I -B Tools/ci/test_playmode_plan.py
"""
import importlib.util
import tempfile
import unittest
from pathlib import Path

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("playmode_plan", HERE / "playmode_plan.py")
playmode_plan = importlib.util.module_from_spec(spec)
spec.loader.exec_module(playmode_plan)

DOOR_PREFAB = "0123456789abcdef0123456789abcdef"


def fixture(name, usings=(), guids=()):
    lines = [f"using {using};" for using in usings]
    lines += ["namespace SS3D.Tests", "{", f"    public class {name} : ScenarioFixture", "    {"]
    lines += [f'        private const string Prefab = "{guid}";' for guid in guids]
    lines += ["        [UnityTest]", "        public IEnumerator Works() { yield break; }", "    }", "}"]
    return "\n".join(lines) + "\n"


def cs(path, *lines):
    return {"filename": path, "patch": "@@ -1 +1 @@\n" + "\n".join(lines)}


class PlayModePlanTests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.addCleanup(self.dir.cleanup)
        self.root = Path(self.dir.name)
        self.write("Assets/Scripts/SS3D/Systems/Audio/Jukebox.cs", "namespace SS3D.Systems.Audio { class Jukebox {} }")
        self.write("Assets/Scripts/SS3D/Systems/Doors/Door.cs", "namespace SS3D.Systems.Doors { class Door {} }")
        self.write("Assets/Content/Doors/Door.prefab.meta", f"fileFormatVersion: 2\nguid: {DOOR_PREFAB}\n")
        self.write("Assets/Scripts/Tests/PlayMode/Scenarios/AudioScenarios.cs", fixture("AudioScenarios", ["SS3D.Systems.Audio"]))
        self.write("Assets/Scripts/Tests/PlayMode/Scenarios/DoorScenarios.cs", fixture("DoorScenarios", guids=[DOOR_PREFAB]))
        self.write("Assets/Scripts/Tests/PlayMode/Scenarios/SlowScenarios.cs", fixture("SlowScenarios", ["SS3D.Systems.Doors"]))
        self.write("Assets/Scripts/Tests/PlayMode/GeneralTests/PlayModePrerequisites.cs", fixture("PlayModePrerequisites"))
        # A fixture split over two files: the tests live only in the second part.
        self.write("Assets/Scripts/Tests/PlayMode/Scenarios/SplitScenarios.cs",
                   "namespace SS3D.Tests\n{\n    public partial class SplitScenarios : ScenarioFixture { }\n}\n")
        self.write("Assets/Scripts/Tests/PlayMode/Scenarios/SplitScenarios.ZeroG.cs",
                   "using SS3D.Systems.Audio;\nnamespace SS3D.Tests\n{\n    public partial class SplitScenarios\n    {\n"
                   "        [UnityTest]\n        public IEnumerator Floats() { yield break; }\n    }\n}\n")
        explicit = fixture("ShotsScenarios", ["SS3D.Systems.Audio"]).replace(
            "    public class", '    [Explicit("Captures pictures")]\n    public class')
        self.write("Assets/Scripts/Tests/PlayMode/Scenarios/ShotsScenarios.cs", explicit)
        self.costs = {"SplitScenarios": 15, "AudioScenarios": 30, "DoorScenarios": 20, "SlowScenarios": 11 * 60, "PlayModePrerequisites": 12}

    def write(self, path, text):
        target = self.root / path
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_text(text)

    def plan(self, files, messages=(), body=None):
        return playmode_plan.plan(self.root, files, list(messages), self.costs, body)

    def test_plain_code_and_content_need_no_playmode(self):
        result = self.plan([cs("Assets/Scripts/SS3D/Systems/Audio/Jukebox.cs", "+    float volume = 1f;"),
                            {"filename": "Assets/Content/Doors/Door.prefab", "patch": "+m_Name: Door"}])
        self.assertEqual("none", result["tier"])
        self.assertTrue(playmode_plan.summary(result).startswith("Not needed"))

    def test_a_networked_line_selects_the_fixtures_using_that_folder_plus_the_core(self):
        result = self.plan([cs("Assets/Scripts/SS3D/Systems/Audio/Jukebox.cs", "+    [ObserversRpc]")])
        self.assertEqual("selected", result["tier"])
        self.assertEqual(["AudioScenarios", "PlayModePrerequisites", "SplitScenarios"], result["fixtures"])
        self.assertAlmostEqual(57 / 60, result["minutes"])

    def test_an_explicit_fixture_is_never_selected(self):
        # A filter naming it would run it; VisionShots then hung a planned run until the job timed out.
        self.assertNotIn("ShotsScenarios", self.plan([cs("Assets/Scripts/SS3D/Systems/Audio/Jukebox.cs", "+    [ServerRpc]")])["fixtures"])
        self.assertNotIn("ShotsScenarios", self.plan([cs("Assets/Scripts/Tests/PlayMode/Scenarios/ShotsScenarios.cs", "+  int x;")])["fixtures"])

    def test_sync_collection_changes_count_as_networked(self):
        self.assertEqual("selected", self.plan([cs("Assets/Scripts/SS3D/Systems/Audio/Jukebox.cs",
                                                   "+        case SyncListOperation.RemoveAt:")])["tier"])

    def test_side_and_ownership_guards_alone_are_not_networked(self):
        # They are in most gameplay code and sent nearly every PR to the full suite (owner, 2026-12-17).
        for line in ("+    if (!IsClientStarted) return;", "-    if (!IsClientInitialized) return;", "+    [Server]",
                     "+    [Client]", "+    if (IsServerInitialized)", "+    if (!IsOwner) return;"):
            with self.subTest(line=line):
                self.assertEqual("none", self.plan([cs("Assets/Scripts/SS3D/Systems/Audio/Jukebox.cs", line)])["tier"])

    def test_comments_tests_and_tools_do_not_count_as_networked(self):
        for entry in (cs("Assets/Scripts/SS3D/Systems/Audio/Jukebox.cs", "+    /// Fed by a SyncVar on the server."),
                      cs("Assets/Scripts/SS3D/Systems/Audio/Jukebox.cs", "+    // [Server] only"),
                      cs("Assets/Scripts/Tests/EditMode/JukeboxTests.cs", "+    Sync(SyncListOperation.Add);"),
                      cs("Tools/Analyzers/Harness.cs", "+    public class SyncVar<T> { }")):
            with self.subTest(entry=entry["filename"]):
                self.assertEqual("none", self.plan([entry])["tier"])

    def test_a_protocol_bump_selects_by_changed_prefab(self):
        result = self.plan([{"filename": "Assets/Content/Doors/Door.prefab", "patch": "+m_Name: Door"}],
                           ["Doors sync their lock\n\nProtocol-Bump: yes"])
        self.assertEqual(["DoorScenarios", "PlayModePrerequisites"], result["fixtures"])
        self.assertEqual("none", self.plan([], ["Mention Protocol-Bump: yes in prose"])["tier"])

    def test_a_changed_playmode_test_runs_itself_not_its_folder_neighbours(self):
        result = self.plan([cs("Assets/Scripts/Tests/PlayMode/Scenarios/AudioScenarios.cs", "+    int x;")])
        self.assertEqual(["AudioScenarios", "PlayModePrerequisites"], result["fixtures"])
        new = self.plan([cs("Assets/Scripts/Tests/PlayMode/Scenarios/NewScenarios.cs", "+    int x;")])
        self.assertIn("NewScenarios", new["fixtures"], "A fixture develop doesn't have yet runs by its file name")

    def test_a_split_fixture_is_one_fixture_and_its_parts_select_it(self):
        result = self.plan([cs("Assets/Scripts/Tests/PlayMode/Scenarios/SplitScenarios.ZeroG.cs", "+    int x;")])
        self.assertEqual(["PlayModePrerequisites", "SplitScenarios"], result["fixtures"])
        self.assertEqual(r"(SS3D\.Tests\.PlayModePrerequisites|SS3D\.Tests\.SplitScenarios)\.",
                         playmode_plan.test_filter(self.root, result["fixtures"]))
        new_part = self.plan([cs("Assets/Scripts/Tests/PlayMode/Scenarios/AudioScenarios.Jukebox.cs", "+    int x;")])
        self.assertIn("AudioScenarios", new_part["fixtures"], "A new part runs the fixture it belongs to")
        self.assertNotIn("AudioScenarios.Jukebox", new_part["fixtures"])

    def test_core_networking_fishnet_and_packages_run_the_core_and_point_at_the_label(self):
        for name in ("Assets/FishNet/Runtime/Object/Synchronizing/SyncList.cs", "Packages/manifest.json",
                     "Assets/Scripts/SS3D/Networking/ProtocolVersion.cs", "Assets/Scripts/SS3D/Core/Behaviours/NetworkActor.cs",
                     "Assets/Scripts/SS3D/Systems/Session/SessionSubSystem.cs",
                     "Assets/Scripts/Tests/PlayMode/Framework/ScenarioFixture.cs"):
            with self.subTest(name=name):
                result = self.plan([{"filename": name, "patch": "+x"}])
                self.assertEqual("selected", result["tier"], "A PR never runs the whole suite on its own")
                self.assertIn("PlayModePrerequisites", result["fixtures"])
                self.assertIn("test:multiplayer", result["reasons"][0])

    def test_a_rule_selection_over_the_cap_is_cut_to_the_core_and_the_prs_own(self):
        result = self.plan([cs("Assets/Scripts/SS3D/Systems/Doors/Door.cs", "+    [ServerRpc]")])
        self.assertEqual("selected", result["tier"])
        self.assertEqual(["PlayModePrerequisites"], result["fixtures"], "SlowScenarios (11 min) is cut")
        self.assertIn("over the 6-min cap", result["reasons"][-1])

    def test_declared_fixtures_run_instead_of_the_rule(self):
        body = "# Testing\n- **PlayMode:** `DoorScenarios`, AudioScenarios.Works (doors sync their lock)\n"
        result = self.plan([cs("Assets/Scripts/SS3D/Systems/Doors/Door.cs", "+    [ServerRpc]")], body=body)
        self.assertEqual("selected", result["tier"])
        self.assertEqual(["AudioScenarios", "DoorScenarios"], result["fixtures"])
        self.assertTrue(playmode_plan.summary(result).startswith("2 fixtures, ~1 min: declared in the PR"))

    def test_declared_none_skips_playmode_even_for_networked_code(self):
        for line in ("none", "None: it only renames a SyncVar's field", "none \u2014 docs"):
            with self.subTest(line=line):
                result = self.plan([cs("Assets/Scripts/SS3D/Systems/Audio/Jukebox.cs", "+    [ObserversRpc]")],
                                   body=f"- **PlayMode:** {line}")
                self.assertEqual("none", result["tier"])
                self.assertEqual("Not needed: the PR declares none", playmode_plan.summary(result))

    def test_the_prs_own_fixtures_run_even_when_it_declares_none(self):
        result = self.plan([cs("Assets/Scripts/Tests/PlayMode/Scenarios/AudioScenarios.cs", "+    int x;")],
                           body="- **PlayMode:** none")
        self.assertEqual(["AudioScenarios"], result["fixtures"])

    def test_the_templates_untouched_line_declares_nothing(self):
        body = "- **PlayMode:** <!-- Fixtures to run, e.g. `LockerScenarios, DragScenarios`, or \"none\" and why. -->\n"
        self.assertEqual("none", self.plan([], body=body)["tier"])
        result = self.plan([cs("Assets/Scripts/SS3D/Systems/Audio/Jukebox.cs", "+    [ObserversRpc]")], body=body)
        self.assertIn("PlayModePrerequisites", result["fixtures"], "Nothing declared: the rule chooses")
        self.assertNotIn("DragScenarios", result["fixtures"], "The comment's example isn't a declaration")

    def test_a_line_naming_no_fixture_declares_nothing(self):
        body = "- **PlayMode:** CI failed four tests on dd0059148; #1858 fails the same four."
        result = self.plan([cs("Assets/Scripts/SS3D/Systems/Audio/Jukebox.cs", "+    [ObserversRpc]")], body=body)
        self.assertIn("AudioScenarios", result["fixtures"], "The rule chooses")

    def test_a_declared_list_over_the_cap_runs_nothing(self):
        result = self.plan([], body="**PlayMode:** SlowScenarios, DoorScenarios")
        self.assertEqual("over", result["tier"])
        self.assertTrue(playmode_plan.summary(result).startswith("Over budget: the declared fixtures take ~11 min"))

    def test_a_declared_name_develop_does_not_have_is_unknown(self):
        result = self.plan([], body="**PlayMode:** DorScenarios")
        self.assertEqual("unknown", result["tier"])
        self.assertIn("DorScenarios", playmode_plan.summary(result))
        new = self.plan([cs("Assets/Scripts/Tests/PlayMode/Scenarios/NewScenarios.cs", "+    int x;")],
                        body="**PlayMode:** NewScenarios")
        self.assertEqual(["NewScenarios"], new["fixtures"], "A fixture the PR adds may be declared")

    def test_a_diff_too_large_to_show_counts_as_networked(self):
        self.assertEqual("selected", self.plan([{"filename": "Assets/Scripts/SS3D/Systems/Audio/Jukebox.cs"}])["tier"])

    def test_the_filter_matches_the_chosen_fixtures_by_full_name(self):
        flt = playmode_plan.test_filter(self.root, ["AudioScenarios", "PlayModePrerequisites"])
        self.assertEqual(r"(SS3D\.Tests\.AudioScenarios|SS3D\.Tests\.PlayModePrerequisites)\.", flt)


if __name__ == "__main__":
    unittest.main()
