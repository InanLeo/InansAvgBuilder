#if UNITY_EDITOR
using System;
using System.Linq;
using COMMANDS;
using DIALOGUE.LogicalLines;
using static DIALOGUE.LogicalLines.LogicalLineUtilities.Encapsulation;
using static DIALOGUE.LogicalLines.LogicalLineUtilities.Conditions;

namespace DIALOGUE
{
    internal sealed partial class StoryRunner
    {
        internal const string InputKey = "Tests/NestedInput";
        internal const string MixedKey = "Tests/MixedBranch";
        internal const string AuthoredKey = "Dialogue Files/testing/testFile";
        private const string AuthoredVersion = "C2BB3FBAF8B8A9F8EAEC54781124768B18636028AEB15228AA218284CB0D0586";
        private const string NameVariable = "VN.mainCharName";
        private const string NameCondition = "$VN.mainCharName == \"Spiderman\"";
        internal Conversation InputSource { get; }
        internal string InputTitle => LL_Input.Prompt(Line);
        internal int NameCommits { get; private set; }

        // A checked, acyclic window. Source is the actual child view. Next is the first executable
        // physical index, including an enclosing continuation when the local body ends in a child.
        private sealed class BranchStep
        {
            internal DialogueOrigin Source;
            internal int Next;
            internal string Condition;
            internal string[] Titles;
            internal int[] Arms;
            internal bool Input;
            internal string Assignment;
        }

        private BranchStep[] branches;
        private readonly DialogueOrigin inputRoot;
        private int windowEnd;

        internal StoryRunner(Conversation source)
        {
            InputSource = source ?? throw new ArgumentNullException(nameof(source));
            inputRoot = source.Origin;
        }

        internal void BeginTextInput(Conversation source)
        {
            if (Started) throw new InvalidOperationException();
            Origin = source?.Origin;
            bool authored = Origin?.ResourceKey == AuthoredKey;
            if (SessionChanged || source != InputSource || Origin != inputRoot || Origin == null || Origin.Parent != null ||
                Origin.Locale != "zh-Hans" || source.GetProgress() != 0 ||
                !(authored && Origin.Version == AuthoredVersion && source.Count >= 57 ||
                  Origin.Version == "1" && (Origin.ResourceKey == InputKey && source.Count == 11 ||
                  Origin.ResourceKey == MixedKey && source.Count > 0 && source.Count <= 96)))
            {
                Reject(inputRoot?.ResourceKey ?? InputKey, 1, "仅支持已核实的输入样例。");
                return;
            }
            if (!VariableStore.TryGetValue(NameVariable, out object initial) || (initial != null && !(initial is string)))
            {
                Reject(Origin.ResourceKey, authored ? 18 : 6, "玩家名变量无效。");
                return;
            }

            windowEnd = authored ? 57 : source.Count;
            branches = new BranchStep[windowEnd];
            lines = new DialogueLine[windowEnd];
            int first = CompileBody(source, authored ? 14 : 0, windowEnd, windowEnd);
            if (Diagnostic == null) EnterBranch(first);
        }

        private static Conversation ChildView(Conversation parent, DialogueOrigin.Route route, int? option,
            int header, int resume, System.Collections.Generic.List<string> body, System.Collections.Generic.List<int> map)
        {
            var child = new Conversation(body);
            child.SetOrigin(parent.Origin.Child(route, option, header, resume, body, map));
            return child;
        }

        private static Conversation ConditionView(Conversation parent, int header, int resume, EncapsulatedData block, bool positive)
        {
            // Preserve nested braces. Legacy extraction with the delimiters removed loses inner return sites.
            int count = block.lines.Count - 3;
            return ChildView(parent, positive ? DialogueOrigin.Route.If : DialogueOrigin.Route.Else, null,
                header, resume, block.lines.GetRange(2, count), block.parentIndices.GetRange(2, count));
        }

        private static bool ValidBlock(EncapsulatedData block, int end) =>
            block.endingIndex < end && block.lines.Count >= 4 && block.lines[1].Trim() == "{" &&
            block.lines.Last().Trim() == "}" && block.endingIndex == block.startingIndex + block.lines.Count - 1;

        private int CompileBody(Conversation body, int begin, int end, int resume)
        {
            var rows = body.GetLines();
            var source = body.Origin;
            int Next(int index)
            {
                int found = NextNonBlank(rows, index);
                return found < end ? source.SourceLine(found).Value - 1 : resume;
            }
            int first = Next(begin);
            for (int i = begin; i < end && Diagnostic == null; i++)
            {
                string raw = rows[i].Trim();
                if (raw.Length == 0) continue;
                int physical = source.SourceLine(i).Value - 1;
                int Unsupported()
                {
                    Reject(source.ResourceKey, physical + 1, "不支持此分支、输入或赋值语句。");
                    return -1;
                }
                var node = branches[physical] = new BranchStep { Source = source, Next = Next(i + 1) };
                if (raw.StartsWith("if (", StringComparison.Ordinal) && raw.EndsWith(")"))
                {
                    node.Condition = new LL_Condition().ExtractConditon(raw);
                    if (node.Condition != NameCondition && node.Condition != "1 == 1" && node.Condition != "2 > 1")
                        return Unsupported();
                    var yes = RipEncapsulationData(body, i, true);
                    if (!ValidBlock(yes, end)) return Unsupported();
                    int next = yes.endingIndex + 1;
                    bool hasElse = next < end && rows[next].Trim() == "else";
                    var no = hasElse ? RipEncapsulationData(body, next, true) : default;
                    if (hasElse && !ValidBlock(no, end)) return Unsupported();
                    if (hasElse) next = no.endingIndex + 1;
                    node.Next = Next(next);
                    int Arm(EncapsulatedData data, bool positive) => CompileBody(
                        ConditionView(body, i, next, data, positive), 0, data.lines.Count - 3, node.Next);
                    node.Arms = new[] { Arm(yes, true), hasElse ? Arm(no, false) : node.Next };
                    i = next - 1;
                    continue;
                }

                if (raw == "SetPlayerName(<input>)" || raw == "$VN.mainCharName = \"<input>\"")
                {
                    // Parse the literal placeholder before binding. Never split user-supplied names as arguments.
                    node.Assignment = raw[0] == '$' ? "=" :
                        new DL_COMMAND_DATA(DialogueParser.CommandSource(raw)).commands.Single().name;
                    continue;
                }
                if (!string.IsNullOrWhiteSpace(DialogueParser.CommandSource(raw))) return Unsupported();
                var line = lines[physical] = DialogueParser.Parse(rows[i]);
                if (!line.hasDialogue || line.hasComands) return Unsupported();
                if (new LL_Input().Matches(line))
                {
                    node.Input = true;
                    continue;
                }
                if (!raw.StartsWith("choice ", StringComparison.Ordinal))
                {
                    if (line.hasSpeaker && !new[] { "narrator", "Raelin", "Stella" }.Contains(line.speakerData.charName))
                        return Unsupported();
                    continue;
                }
                var block = RipEncapsulationData(body, i, true);
                if (!ValidBlock(block, end)) return Unsupported();
                var choices = new LL_Choice().GetChoiceFromData(block);
                if (choices.Count < 2 || choices.Any(c => c.title.Length == 0 || c.parentIndices == null)) return Unsupported();
                node.Titles = choices.Select(c => c.title).ToArray();
                node.Next = Next(block.endingIndex + 1);
                node.Arms = new int[choices.Count];
                for (int a = 0; a < choices.Count; a++)
                {
                    var choice = choices[a];
                    var arm = ChildView(body, DialogueOrigin.Route.Choice, a, i, block.endingIndex + 1,
                        choice.resultLines, choice.parentIndices);
                    node.Arms[a] = CompileBody(arm, 0, arm.Count, node.Next);
                }
                i = block.endingIndex;
            }
            return first;
        }

        private void EnterBranch(int index)
        {
            while (index < windowEnd)
            {
                var node = branches[index];
                Origin = node.Source;
                if (node.Condition != null)
                {
                    // Compare the linked string as data. An operator in a player name is never an expression.
                    bool result = node.Condition == NameCondition
                        ? VariableStore.TryGetValue(NameVariable, out object name) && Equals(name, "Spiderman")
                        : EvaluateCondition(node.Condition);
                    index = node.Arms[result ? 0 : 1];
                    continue;
                }
                if (node.Input && node.Next < windowEnd && branches[node.Next]?.Assignment != null)
                    Current = new Step(index, -1, Wait.TextInput, false, node.Next);
                else if (node.Titles != null)
                    Current = new Step(index, -1, Wait.Choice, false, -1);
                else if (node.Input || node.Assignment != null)
                    Reject(Origin.ResourceKey, index + 1, "输入必须与有效的玩家名赋值配对。");
                else
                    Enter(index, 0);
                return;
            }
            Origin = inputRoot;
            Current = new Step(Current?.Instruction ?? -1, Current?.SegmentOffset ?? 0, Wait.Finished, false, windowEnd);
        }

        private bool SourceIntact(int index)
        {
            if (InputSource.Origin == inputRoot) return true;
            Reject(inputRoot.ResourceKey, index + 1, "等待期间来源已更改。");
            return false;
        }

        internal bool CancelText(Step request)
        {
            if (SessionChanged || request == null || request != Current || request.Reason != Wait.TextInput) return false;
            Cancel();
            return true;
        }

        internal bool SubmitText(Step request, string value)
        {
            if (SessionChanged || request == null || request != Current || request.Reason != Wait.TextInput ||
                string.IsNullOrEmpty(value) || !SourceIntact(request.NextInstruction)) return false;
            int index = request.NextInstruction;
            var node = branches[index];
            Origin = node.Source;
            Current = new Step(index, -1, Wait.Assignment, false, node.Next);
            bool written = node.Assignment == "=" ? VariableStore.TrySetValue(NameVariable, value) :
                CommandManager.instance != null && CommandManager.instance.TrySetTrialName(node.Assignment, value);
            if (SessionChanged || Current.Terminal) return false;
            if (!written || !VariableStore.TryGetValue(NameVariable, out object actual) || !Equals(actual, value))
            {
                Reject(Origin.ResourceKey, index + 1, "无法写入玩家名。");
                return false;
            }
            NameCommits++;
            EnterBranch(node.Next);
            return true;
        }
    }
}
#endif
