#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using SS3D.Core;
using SS3D.Core.Settings;
using SS3D.Networking;
using SS3D.Permissions;
using SS3D.Systems.Comms;
using SS3D.Systems.IngameConsoleSystem;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.Rounds;
using SS3D.Systems.Votes;
using SS3D.Tests.Recording;
using SS3D.UI.Shell;
using SS3D.UI.Shell.MainMenu;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SS3D.Tests.Recordings
{
    /// <summary>
    /// Kick, ban and votes (admin-tools.md §7, round-config.md §7a). All of it is text on the player's screen, so each scene has
    /// the one view. A host can't be kicked, so what a kicked player reads is staged, and the caption says so.
    /// </summary>
    public sealed class ServerModerationRecording : Recording.Recording
    {
        private const string Rowdy = "Loud Larry";
        private const string Reason = "shouting over the radio";
        private const float VoteSeconds = 7f;

        // RuntimeStation's Crew Quarters: open floor from x 5 to 15 and z -12 to -2.
        private static readonly Vector3 OpenFloor = new(9.5f, 0f, -7f);

        protected override Shot[] Shots => new[] { Shot.GameView };

        private static string Host => LocalPlayer.Ckey;

        protected override void Script()
        {
            Scene("Ban, list and unban", OpenFloor, BorrowBanList, BanListAndUnban);
            Scene("Refused bans", OpenFloor, BorrowQuietly, Refusals);
            Scene("What a kicked or banned player reads (staged)", OpenFloor, null, Dialogs);
            Scene("Vote for the next map", OpenFloor, NewVotes, NextMap);
            Scene("Vote to restart, with an admin online", OpenFloor, NewVotes, RestartWithAnAdmin);
            Scene("Vote to restart, with no admin", OpenFloor, NewVotes, RestartWithoutAnAdmin);
        }

        /// <summary>A list of the film's own, in a temporary folder: the server's stays unread and unwritten.</summary>
        private static IEnumerator BorrowBanList()
        {
            string file = Path.Combine(Path.GetTempPath(), "ss3d-film-" + Path.GetRandomFileName(), "bans.jsonl");
            SubSystems.Get<PlayerSubSystem>().UseBansForTesting(new BanList(new BanStore(file), () => DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
            yield break;
        }

        private static IEnumerator NewVotes()
        {
            SubSystems.Get<VoteSubSystem>().SetTimesForTesting(VoteSeconds);
            yield return LinesFade();
        }

        private static IEnumerator BorrowQuietly()
        {
            yield return BorrowBanList();
            yield return LinesFade();
        }

        /// <summary>The last scene's lines in the chat column go first.</summary>
        private static IEnumerator LinesFade() => Hold(OocColumnModel.ShowSeconds + OocColumnModel.FadeSeconds);

        private IEnumerator BanListAndUnban()
        {
            yield return OpenConsole();
            Say("An admin bans a player for a week, with a reason", replay: true);
            yield return Command($"ban \"{Rowdy}\" 7d {Reason}", "Banned");
            yield return Hold(1.1f);
            Say("The list says who, why, how long and by whom", replay: true);
            yield return Command("banlist", "7 days left");
            yield return Hold(1.4f);
            Say("And lifts it again", replay: true);
            yield return Command($"unban \"{Rowdy}\"", "Unbanned");
            yield return Hold(1f);
            yield return Player.Tap(Key.F12);
            Say("The other admins read about both in their chat; nobody else does", replay: true);
            yield return Hold(2.6f);
        }

        private IEnumerator Refusals()
        {
            yield return OpenConsole();
            Say("You can't ban yourself", replay: true);
            yield return Command($"ban {Host} 1d testing", "yourself");
            yield return Hold(1.2f);
            Say("A length with no unit is refused, not guessed", replay: true);
            yield return Command($"ban \"{Rowdy}\" 7 {Reason}", "is not a length");
            yield return Hold(1.6f);
            Say("Only someone connected can be kicked", replay: true);
            yield return Command($"kick \"{Rowdy}\" {Reason}", "isn't connected");
            yield return Hold(1.4f);
            yield return Player.Tap(Key.F12);
        }

        /// <summary>The game's own dialog and wording, put up here: only another player's screen would really show them.</summary>
        private IEnumerator Dialogs()
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            Ban ban = new() { id = 12, ckey = Rowdy, reason = Reason, expiresAt = now + (7 * 86400) };
            SubSystems.Get<UiShellSubSystem>().TryGetLayer(UiLayer.Modal, out VisualElement layer);
            MainMenuView menu = new(AssetDatabase.LoadAssetAtPath<MainMenuAssetCatalog>(MainMenuAssetPaths.Catalog));
            menu.Attach(layer);
            try
            {
                Say("Staged: what a kicked player reads. They may rejoin at once", replay: true);
                Lose(menu, DisconnectCode.Kicked, Reason + ".");
                yield return Hold(3.2f);
                Say("Staged: what a banned player reads, now and whenever they try again", replay: true);
                Lose(menu, DisconnectCode.Banned, BanRules.RefusalText(ban, now));
                yield return Hold(4.2f);
            }
            finally
            {
                menu.Detach();
            }
        }

        private static void Lose(MainMenuView menu, DisconnectCode code, string text) => menu.Present(new MainMenuPresentation
        {
            Screen = MainMenuScreen.Connecting,
            PlayerName = Rowdy,
            OperationName = "Classic SS3D",
            OperationAddress = "ss3d.example",
            OperationFailed = true,
            OperationLost = true,
            OperationReason = ConnectionNotices.Describe(code, text),
        });

        private IEnumerator NextMap()
        {
            ServerSettingsService settings = SubSystems.Get<ServerSettingsService>();
            string before = settings.Current.Map;
            Say("Any player can start a vote in chat", replay: true);
            yield return Type("/vote map");
            yield return Hold(1.2f);
            Say("Everyone votes by number", replay: true);
            yield return Type("/vote 2");
            Say("The vote closes (after 60 seconds; shortened here)");
            yield return WaitFor(() => SubSystems.Get<VoteSubSystem>().Running == null, "the vote ends", 10f);
            Say("The next round plays the winner", replay: true);
            yield return WaitFor(() => settings.Current.Map != before, "the map setting changes");
            yield return Hold(2.6f);
            settings.ServerSetVotedMap(before);
        }

        private IEnumerator RestartWithAnAdmin()
        {
            yield return Type("/vote restart", "A vote to restart the round");
            yield return Hold(0.8f);
            yield return Type("/vote yes", "It takes more than half of everyone connected");
            yield return WaitFor(() => SubSystems.Get<VoteSubSystem>().Running == null, "the vote ends", 10f);
            Say("It passes, but an admin is online: it is up to them", replay: true);
            yield return Hold(3f);
            if (SubSystems.Get<RoundSubSystem>().CurrentRoundState != RoundState.Ongoing)
            {
                throw new InvalidOperationException("the round ended with an admin online");
            }
        }

        private IEnumerator RestartWithoutAnAdmin()
        {
            PermissionSubSystem permissions = SubSystems.Get<PermissionSubSystem>();
            permissions.TryGetUserRole(Host, out ServerRoleTypes role);
            permissions.ChangeUserPermission(Host, ServerRoleTypes.User);
            try
            {
                yield return Type("/vote restart", "The same vote, with no admin online");
                yield return Hold(0.8f);
                yield return Type("/vote yes");
                yield return WaitFor(() => SubSystems.Get<VoteSubSystem>().Running == null, "the vote ends", 10f);
                Say("It passes, and the round ends", replay: true);
                yield return WaitFor(() => SubSystems.Get<RoundSubSystem>().CurrentRoundState != RoundState.Ongoing, "the round ends");
                yield return Hold(5f);
            }
            finally
            {
                permissions.ChangeUserPermission(Host, role);
            }
        }

        /// <summary>Types a line in the say box, letter by letter near enough, and sends it.</summary>
        private IEnumerator Type(string line, string caption = null)
        {
            if (caption != null)
            {
                Say(caption);
            }

            LocalSpeechBubbleController chat = Object.FindAnyObjectByType<LocalSpeechBubbleController>();
            for (int typed = 1; typed <= line.Length; typed += 2)
            {
                chat.ComposeWith(line.Substring(0, typed), send: false);
                yield return Hold(0.06f);
            }

            chat.ComposeWith(line, send: false);
            yield return Hold(0.5f);
            chat.ComposeWith(line, send: true);
        }

        /// <summary>Its log keeps the studio's own <c>heal</c> lines: the two scenes start with those above.</summary>
        private IEnumerator OpenConsole()
        {
            yield return Player.Tap(Key.F12);
            yield return WaitFor(() => Line() != null && Line().focusController?.focusedElement != null, "the console opens");
            yield return Hold(0.3f);
        }

        /// <summary>Types a command in the open console, runs it, and fails the scene unless the answer says <paramref name="expected"/>.</summary>
        private static IEnumerator Command(string line, string expected)
        {
            for (int typed = 2; typed < line.Length; typed += 3)
            {
                Show(line.Substring(0, typed));
                yield return Hold(0.04f);
            }

            Show(line);
            yield return Hold(0.5f);
            Line().value = string.Empty;
            string answer = null;
            void Hear(string text) => answer = text;
            CommandsController console = SceneRegistry<CommandsController>.All[0];
            console.AnswerShown += Hear;
            try
            {
                console.ClientProcessCommand(line);
                yield return WaitFor(() => answer != null, $"'{line}' is answered");
            }
            finally
            {
                console.AnswerShown -= Hear;
            }

            if (!answer.Contains(expected))
            {
                throw new InvalidOperationException($"'{line}' answered: {answer}");
            }
        }

        /// <summary>Puts <paramref name="typed"/> in the console's line, with the caret behind it.</summary>
        private static void Show(string typed)
        {
            Line().value = typed;
            Line().SelectRange(typed.Length, typed.Length);
        }

        private static VisualElement DebugLayer()
        {
            SubSystems.Get<UiShellSubSystem>().TryGetLayer(UiLayer.Debug, out VisualElement layer);
            return layer;
        }

        private static TextField Line() => DebugLayer().Q<TextField>("con-field");
    }
}
#endif
