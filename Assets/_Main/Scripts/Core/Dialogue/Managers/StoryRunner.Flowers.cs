#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using DIALOGUE.LogicalLines;
using VISUALNOVEL;
using static DIALOGUE.LogicalLines.LogicalLineUtilities.Encapsulation;
using static DIALOGUE.LogicalLines.LogicalLineUtilities.Expression;
using static DIALOGUE.LogicalLines.LogicalLineUtilities.Conditions;

namespace DIALOGUE
{
    internal sealed partial class StoryRunner
    {
        internal const string FlowerKey = "Dialogue Files/testing/Load2";
        private const string FlowerVersion = "A777E4319527473D7804C3452336F155C3CCBB113850F99BEC004177ACCA87BE";
        internal bool FlowerTrial { get; }
        internal DialogueOrigin RewardOrigin { get; private set; }
        internal string[] ChoiceTitles => branches == null ? options.Select(o => o.title).ToArray() :
            branches[Current.Instruction].Titles.ToArray();

        private (string title, string variable, object amount, DialogueOrigin origin)[] options;
        private DialogueOrigin ifArm, elseArm;
        private string condition;
        private int parentIndex;

        internal StoryRunner(bool flowers = false) => FlowerTrial = flowers;

        // This sample starts at the two assignments on rows 7–8 and ends at the heading on row 28.
        // Validate the complete window before writing a variable. All branch indices are physical.
        internal void BeginFlowers(Conversation source) => PrepareFlowers(source, false);

        private void PrepareFlowers(Conversation source, bool detached)
        {
            if (Started) throw new InvalidOperationException();
            Origin = source?.Origin;
            if (!FlowerTrial || (!detached && SessionChanged) || Origin == null || Origin.Parent != null ||
                Origin.ResourceKey != FlowerKey || Origin.Locale != "zh-Hans" || Origin.Version != FlowerVersion ||
                source.GetProgress() != 0 || source.Count < 28)
            {
                Reject(Origin?.ResourceKey ?? FlowerKey, 1, "仅支持已核实的简体中文送花样例，请返回主菜单重新开始。");
                return;
            }

            var raw = source.GetLines();
            var block = RipEncapsulationData(source, 9, true);
            var choices = new LL_Choice().GetChoiceFromData(block);
            if (choices.Count != 2 || block.endingIndex != 15)
            {
                Reject(FlowerKey, 10, "送花选项或返回位置与已核实的样例不符。");
                return;
            }

            options = new (string, string, object, DialogueOrigin)[choices.Count];
            for (int i = 0; i < choices.Count; i++)
            {
                var arm = choices[i];
                var origin = Origin.Child(DialogueOrigin.Route.Choice, i, 9, block.endingIndex + 1,
                    arm.resultLines, arm.parentIndices);
                if (origin == null || arm.resultLines.Count != 1 ||
                    !Assignment(arm.resultLines[0], "+=", out string variable, out object amount))
                {
                    Reject(FlowerKey, arm.startIndex + 1, "不支持此选项的赋值语句。");
                    return;
                }
                options[i] = (arm.title, variable, amount, origin);
            }

            int header = NextNonBlank(raw, block.endingIndex + 1);
            var positive = RipEncapsulationData(source, header);
            var negative = RipEncapsulationData(source, positive.endingIndex + 1);
            int resume = negative.endingIndex + 1;
            ifArm = Origin.Child(DialogueOrigin.Route.If, null, header, resume, positive.lines, positive.parentIndices);
            elseArm = Origin.Child(DialogueOrigin.Route.Else, null, header, resume, negative.lines, negative.parentIndices);
            parentIndex = NextNonBlank(raw, resume);
            if (header != 17 || ifArm?.SourceLine(0) != 20 || elseArm?.SourceLine(0) != 24 ||
                positive.lines.Count != 1 || negative.lines.Count != 1 || resume != 25 || parentIndex != 27)
            {
                Reject(FlowerKey, header + 1, "不支持此条件分支或返回位置。");
                return;
            }
            condition = new LL_Condition().ExtractConditon(raw[header].Trim());

            lines = new DialogueLine[parentIndex + 1];
            foreach (int i in new[] { 9, 19, 23, parentIndex })
            {
                lines[i] = DialogueParser.Parse(raw[i]);
                if (!lines[i].hasDialogue || lines[i].hasComands || lines[i].dialoguesData.segments.Count != 1)
                {
                    Reject(FlowerKey, i + 1, "不支持此样例的对白格式。");
                    return;
                }
            }

            if (!Assignment(raw[6], "=", out string first, out object firstValue) ||
                !Assignment(raw[7], "=", out string second, out object secondValue) ||
                first != options[0].variable || second != options[1].variable || first == second ||
                (!detached && (VariableStore.HasVariable(first) || VariableStore.HasVariable(second))))
            {
                Reject(FlowerKey, 7, "送花样例需要全新会话及有效的初始赋值。");
                return;
            }
            if (!detached)
            {
                VariableStore.CreateVariable(first, firstValue);
                VariableStore.CreateVariable(second, secondValue);
            }
            Current = new Step(9, -1, Wait.Choice, false, -1);
        }

        private bool SessionChanged => VNManager.Session.Trial != this;

        private static int NextNonBlank(List<string> rows, int index)
        {
            while (index < rows.Count && string.IsNullOrWhiteSpace(rows[index])) index++;
            return index;
        }

        private static bool Assignment(string raw, string expected, out string variable, out object value)
        {
            var parts = Regex.Split(raw.Trim(), REGEX_ARITHMATIC);
            variable = parts[0].Trim().TrimStart(VariableStore.VARIABLE_ID);
            value = null;
            if (parts.Length != 3 || parts[1] != expected) return false;
            value = CalculateValue(new[] { parts[2] });
            return value is int;
        }

        internal bool Choose(Step request, int answer)
        {
            if (SessionChanged || request == null || request != Current || request.Reason != Wait.Choice ||
                answer < 0) return false;
            if (branches != null)
            {
                var arms = branches[request.Instruction].Arms;
                if (answer >= arms.Length || !SourceIntact(request.Instruction)) return false;
                EnterBranch(arms[answer]);
                return true;
            }
            if (answer >= options.Length) return false;

            var selected = options[answer];
            RewardOrigin = selected.origin;
            int row = RewardOrigin.SourceLine(0).Value;
            // Retire the choice before any user-defined variable setter can re-enter this runner.
            Current = new Step(row - 1, -1, Wait.Assignment, false, RewardOrigin.ReturnLine.Value - 1);
            if (!VariableStore.TryGetValue(options[1 - answer].variable, out object other) || !(other is int) ||
                !VariableStore.TryGetValue(selected.variable, out object current) || !(current is int) ||
                !VariableStore.TrySetValue(selected.variable, new LL_Operator().ConcatenateOrAdd(selected.amount, current)))
            {
                Reject(FlowerKey, row, "好感度变量无效，无法执行送花选项。");
                return false;
            }
            if (SessionChanged || Current.Terminal) return false;
            Origin = EvaluateCondition(condition) ? ifArm : elseArm;
            Current = new Step(Origin.SourceLine(0).Value - 1, 0, Wait.Reveal, false, parentIndex);
            return true;
        }
    }
}
#endif
