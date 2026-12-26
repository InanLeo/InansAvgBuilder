#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
using System;
using System.Collections;
using System.Linq;
using COMMANDS;
using CHARACTERS;
using UnityEngine;
using VISUALNOVEL;
using Wait = DIALOGUE.StoryRunner.Wait;

namespace DIALOGUE
{
    public partial class ConversationManager
    {
        private static StoryRunner Route => VNManager.Session.Route;

        // Player compilation needs a dedicated define. Only a batch isolation build can
        // opt in, and only at a new game. Restored files always follow their original reader.
        internal static bool YuriRouteRequested()
        {
            if (!Application.isBatchMode || Application.companyName != "P0Isolation") return false;
#if UNITY_EDITOR
            if (!Application.productName.StartsWith("GoldfishP6a", StringComparison.Ordinal)) return false;
#else
            if (!Application.productName.StartsWith("GoldfishP8", StringComparison.Ordinal)) return false;
#endif
            return Environment.GetCommandLineArgs().Contains("-goldfishYuriRoute");
        }

        private Coroutine StartYuriRoute(StoryRunner runner, Conversation source)
        {
            if (runner.Started || process != null || !conversationQueue.isEmpty())
            {
                Debug.LogWarning("章节正在运行，无法替换当前进度。");
                return null;
            }
            ClearSegmentSource();
            userPrompt = revealRequested = false;
            PromptStartedAt = Time.realtimeSinceStartupAsDouble;
            if (!PrepareYuriRoute(runner, source))
            {
                Debug.LogWarning(runner.Diagnostic);
                return null;
            }
            CommandManager.instance.EnableOperationOwnership();
            return process = dialogueSystem.StartCoroutine(RunYuriRoute(runner));
        }

        private const string Yuri = "Dialogue Files/Yuri event DEMO";
        private const string Tsumugi = "Dialogue Files/Tsumugi Dream DEMO";
        private const string Honda = "Dialogue Files/Honda event DEMO";
        private const string Natasha = "Dialogue Files/Natasha Dream DEMO";
        private static readonly bool FullDemo = Environment.GetCommandLineArgs().Contains("-p8FullDemo");
        private static readonly bool ThroughTsumugi = FullDemo || Environment.GetCommandLineArgs().Contains("-p8ThroughTsumugi");

        private static bool VerifiedEdition(Conversation source, string key)
        {
            var origin = source.Origin;
            bool english = origin.Locale == "en";
            if (origin.ResourceKey != key + (english ? "_eng" : "")) return false;
            return key switch
            {
                Yuri => ChapterWindow(source) == 3,
                Tsumugi => ChapterWindow(source) == 5,
                Honda => origin.Version == (english
                    ? "793AE7C39CAB2F7F10A6C086FDD8E0353D136E8F78178A4F62A0C9B9075F20B2"
                    : "6614094C90AF41AF5476D7D4D9CB94D925F7034CE991B43C8C8132269615DCFA"),
                Natasha => origin.Version == (english
                    ? "96FE5D454C269D8834BEA1154EB58DC58FA1164A44858323679689A2B65C3B98"
                    : "3D40C88511DBAB50FEBEA24A519C326121BFCFB8148F2F9BABD6FC5459227111"),
                _ => false
            };
        }

        // Only single calls in these immutable resources may reproduce verified legacy failures.
        private static bool KnownRejection(Conversation source, int row, string name, string[] args)
        {
            if (source?.Origin == null || !ThroughTsumugi) return false;
            string raw = source.GetLines()[row - 1];
            if (VerifiedEdition(source, Tsumugi))
            {
                if (args.Length != 0 || raw != name + "()") return false;
                if (row == 331 && name == "Honda Mon.Hide")
                    return !CharacterManager.instance.HasCharacter("Honda Mon");
                return row == 333 && name == "Honda Yuuichiro" &&
                    CommandManager.instance.Contracts.Find("", name) == null;
            }
            if (!FullDemo || !VerifiedEdition(source, Natasha)) return false;
            if (source.Origin.Locale == "en")
                return (row == 30 || row == 119 || row == 326) && name == "Playsfx" &&
                    args.Length == 1 && raw == "Playsfx(" + args[0] + ")" &&
                    Resources.Load<AudioClip>(FilePaths.GetPathToResources(FilePaths.resources_SFX, args[0])) == null;
            if (row == 63 && name == "stop" && raw == "stop()")
                return CommandManager.instance.Contracts.Find("", name) == null;
            return row == 292 && name == "SetLayerMedia" &&
                raw == "SetLayerMedia(Cinematic Shot74 -l 1 -i false -spd 0.8 -l true)";
        }

        private static bool PrepareYuriRoute(StoryRunner runner, Conversation source)
        {
            int row = 1;
            try
            {
                string key = runner.ChapterExits switch
                {
                    0 when runner.Chapter == null => Yuri,
                    0 => Tsumugi,
                    1 when ThroughTsumugi => Honda,
                    2 when FullDemo => Natasha,
                    _ => throw new InvalidOperationException("试验路线已结束。")
                };
                var origin = source?.Origin;
                if (origin == null || source.GetProgress() != 0 || origin.Parent != null ||
                    (origin.Locale != "en" && origin.Locale != "zh-Hans") ||
                    (runner.Chapter != null && runner.Origin.Locale != origin.Locale) ||
                    !VerifiedEdition(source, key))
                    throw new InvalidOperationException("章节或语言版本未经验证。");

                // Use the raw legacy parser and registry for these immutable editions. No
                // projection may supply a guessed receiver, argument, translation or default.
                var catalog = CommandManager.instance.Contracts;
                int length = FullDemo || key == Yuri || (key == Tsumugi && ThroughTsumugi) ? source.Count : 5;
                var parsed = new DialogueLine[length];
                int speech = 0, segments = 0, commands = 0;
                for (int index = 0; index < length; index++)
                {
                    row = index + 1;
                    string raw = source.GetLines()[index];
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    var line = parsed[index] = DialogueParser.Parse(raw);
                    var calls = catalog.Project(origin.ResourceKey, row, raw);
                    if (line.hasDialogue == line.hasComands || (line.commandData?.commands.Count ?? 0) != calls.Count)
                        throw new InvalidOperationException("行结构与已核实的脚本不符。");
                    if (line.hasDialogue)
                    {
                        speech++;
                        segments += line.dialoguesData.segments.Count;
                    }
                    foreach (var call in calls)
                    {
                        var command = line.commandData.commands[call.Ordinal - 1];
                        const CommandIssue legacyFlags = CommandIssue.ReceiverUnverified | CommandIssue.TargetsUnverified |
                            CommandIssue.UnusedFlag | CommandIssue.DiscardedTerminator | CommandIssue.EmptyTargets;
                        bool unavailable = calls.Count == 1 && !call.ExplicitWait &&
                            (call.Issues == CommandIssue.Unknown || call.Issues == CommandIssue.DuplicateFlag) &&
                            KnownRejection(source, row, call.Name, command.arguments);
                        if ((!unavailable && (call.Definition == null || (call.Issues & ~legacyFlags) != 0)) ||
                            call.Name != command.name || call.ExplicitWait != command.waitForCompletionm ||
                            !command.arguments.SequenceEqual(call.Tokens.Select(t => t.Text)))
                            throw new InvalidOperationException($"未验证的指令 {call.Name}（{call.Issues}）。");
                        commands++;
                    }
                }
                bool english = origin.Locale == "en";
                var expected = key switch
                {
                    Yuri => (172, 279, english ? 200 : 199),
                    Tsumugi when ThroughTsumugi => (96, 119, english ? 151 : 152),
                    Honda when FullDemo => (131, 161, 141),
                    Natasha when FullDemo => english ? (157, 233, 219) : (156, 231, 220),
                    _ => (2, 2, 3)
                };
                if ((speech, segments, commands) != expected)
                    throw new InvalidOperationException("章节内的对白或指令数量不符。");
                return runner.ActivateChapter(source, parsed);
            }
            catch (Exception error)
            {
                runner.RejectIncoming(source, row, "章节验证失败。 " + error.Message);
                return false;
            }
        }

        private IEnumerator RunYuriRoute(StoryRunner runner, StoryRunner.Step restoredPrompt = null)
        {
            while (Route == runner && !runner.Current.Terminal)
            {
                var step = runner.Current;
                if (step.Reason == Wait.Transition)
                {
                    CancelChapterOperations();
                    if (!PrepareYuriRoute(runner, runner.Incoming)) break;
                    continue;
                }
                if (runner.Chapter.Origin != runner.Origin || runner.Chapter.GetProgress() != step.Instruction)
                {
                    runner.Reject(step, "章节来源已变化。");
                    break;
                }
                var line = runner.Line;
                if (step.Reason == Wait.Commands)
                {
                    yield return RunChapterCommands(runner, step, line);
                    yield return null;
                }
                else
                {
                    if (restoredPrompt == step)
                        restoredPrompt = null; // The verified scene already displays this exact wait.
                    else
                        yield return Line_RunDialogue(runner.Chapter, line);
                    if (Route != runner || runner.Current.Terminal) break;
                    var prompt = runner.Current;
                    if (prompt.Reason != Wait.Confirm || prompt.Instruction != step.Instruction)
                    {
                        runner.Reject(prompt, "对白尚未到达确认点。");
                        break;
                    }
                    yield return WaitForUserInput();
                    FinishBackground(runner);
                    if (Route != runner || runner.Current != prompt) break;
                    dialogueSystem.OnSystemPrompt_Clear();
                    if (runner.Confirm(prompt, Time.frameCount) != StoryRunner.Input.Advance)
                        runner.Reject(prompt, "当前确认请求已失效。");
                }
                ClearSegmentSource();
            }
            CancelChapterOperations();
            if (runner.Diagnostic != null) Debug.LogWarning(runner.Diagnostic);
            else if (runner.Current.Reason == Wait.Finished)
                Debug.Log("章节试验已在核实的终点停止。");
            process = null;
        }

        // The shared presenter renders the exact segment selected by the runner.
        // Its local loop index checks order and never writes the conversation cursor.
        private static bool AcceptSignal(StoryRunner owner, StoryRunner.Step signal, int index, int part)
        {
            if (owner != Route || signal != owner.Current) return false;
            if (signal.Reason == Wait.Pause) owner.Complete(signal);
            else if (signal.Reason == Wait.Confirm) owner.Confirm(signal, Time.frameCount);
            var current = owner.Current;
            if (current.Reason == Wait.Reveal && current.Instruction == index && current.SegmentOffset == part)
                return true;
            owner.Reject(current, "分段顺序与当前进度不符。");
            return false;
        }
    }
}
#endif
