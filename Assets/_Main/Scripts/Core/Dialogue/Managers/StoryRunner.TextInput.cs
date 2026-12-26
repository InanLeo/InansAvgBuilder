#if UNITY_EDITOR
using System;
using DIALOGUE.LogicalLines;
using static DIALOGUE.LogicalLines.LogicalLineUtilities.Encapsulation;
using static DIALOGUE.LogicalLines.LogicalLineUtilities.Conditions;

namespace DIALOGUE
{
    internal sealed partial class StoryRunner
    {
        internal const string InputKey = "Tests/NestedInput";
        private const string NameVariable = "VN.mainCharName";
        internal Conversation InputSource { get; }
        internal string InputTitle { get; private set; }

        internal StoryRunner(Conversation source) => InputSource = source ?? throw new ArgumentNullException(nameof(source));

        // Preserve nested closing braces and map local indices through the immediate parent.
        // The default legacy extraction drops inner delimiters and cannot locate both returns.
        private static Conversation InputArm(Conversation parent, int end)
        {
            var block = RipEncapsulationData(parent, 0, true);
            if (block.endingIndex != end || block.lines[1] != "{" ||
                !EvaluateCondition(new LL_Condition().ExtractConditon(block.lines[0]))) return null;
            var body = block.lines.GetRange(2, end - 2);
            var indices = block.parentIndices.GetRange(2, end - 2);
            var child = parent.Origin.Child(DialogueOrigin.Route.If, null, 0, end + 1, body, indices);
            if (child?.ReturnLine == null) return null;
            var conversation = new Conversation(body);
            conversation.SetOrigin(child);
            return conversation;
        }

        internal void BeginTextInput(Conversation source)
        {
            if (Started) throw new InvalidOperationException();
            Origin = source?.Origin;
            if (SessionChanged || source != InputSource || Origin == null || Origin.Parent != null ||
                Origin.ResourceKey != InputKey || Origin.Version != "1" || Origin.Locale != "zh-Hans" ||
                source.GetProgress() != 0 || source.Count != 11)
            {
                Reject(InputKey, 1, "仅支持已核实的嵌套输入样例。");
                return;
            }
            var raw = source.GetLines();
            if (raw[0] != "if (1 == 1)" || raw[2] != "if (2 > 1)" ||
                raw[5] != "$VN.mainCharName = \"<input>\"" ||
                !VariableStore.TryGetValue(NameVariable, out object initial) || (initial != null && !(initial is string)))
            {
                Reject(InputKey, 6, "条件、赋值或玩家名变量与输入样例不符。");
                return;
            }

            var outer = InputArm(source, 9);
            var inner = outer == null ? null : InputArm(outer, 5);
            if (inner?.Origin?.SourceLine(0) != 5 || inner.Origin.ReturnLine != 9 || outer.Origin.ReturnLine != 11)
            {
                Reject(InputKey, 3, "嵌套输入样例的返回位置无效。");
                return;
            }

            lines = new DialogueLine[source.Count];
            foreach (int index in new[] { 4, 6, 8, 10 })
            {
                var line = lines[index] = DialogueParser.Parse(raw[index]);
                if (!line.hasDialogue || line.hasComands || line.dialoguesData.segments.Count != 1 ||
                    (index == 4 ? !new LL_Input().Matches(line) : line.speakerData?.charName != "narrator"))
                {
                    Reject(InputKey, index + 1, "样例只支持一次输入和单段旁白。");
                    return;
                }
            }
            InputTitle = LL_Input.Prompt(lines[4]);
            Origin = inner.Origin;
            Current = new Step(4, -1, Wait.TextInput, false, 5);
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
                string.IsNullOrEmpty(value)) return false;
            if (InputSource.Origin != Origin.Parent.Parent)
            {
                Reject(InputKey, 6, "输入期间来源已更改。");
                return false;
            }

            // Only the exact literal assignment above is supported. Never parse user text as a script.
            Current = new Step(request.NextInstruction, -1, Wait.Assignment, false, 6);
            if (!VariableStore.TrySetValue(NameVariable, value))
            {
                Reject(InputKey, 6, "无法写入玩家名。");
                return false;
            }
            if (SessionChanged || Current.Terminal) return false;
            Enter(Current.NextInstruction, 0);
            return true;
        }
    }
}
#endif
