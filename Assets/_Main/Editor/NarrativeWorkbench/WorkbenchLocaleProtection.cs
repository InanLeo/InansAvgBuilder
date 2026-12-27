using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DIALOGUE;
using Signal = DIALOGUE.DL_DIALOGUE_DATA.DIALOGUE_SEGMENT.StartSignal;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    internal interface IWorkbenchLocaleSource
    {
        void ValidateTable(WorkbenchLocaleSet proposal);
        void ValidateTranslation(int index, string text);
    }

    // Preserve authored markers, not character offsets. Only the shared parser
    // decides where a segment begins and whether it clears or appends text.
    internal sealed class WorkbenchLocaleProtection
    {
        private readonly DL_DIALOGUE_DATA original;
        private readonly string[] tokens;
        internal string Controls => string.Join("   ", tokens);

        private static void Plain(string value)
        {
            Require(!string.IsNullOrWhiteSpace(value) && value.Length <= 2000 &&
                !value.Any(char.IsControl) && value.IndexOfAny(new[] { '"', '\\', '\uFFFD' }) < 0,
                "只接受一行完整正文，不能增加引号、控制字符或转义符。");
            try { new UTF8Encoding(false, true).GetByteCount(value); }
            catch (EncoderFallbackException) { throw new InvalidDataException("正文含有无法保存的字符。"); }
        }

        internal WorkbenchLocaleProtection(string text)
        {
            Plain(text);
            original = new DL_DIALOGUE_DATA(text);
            tokens = WorkbenchScript.Tokens(text).ToArray();
            Validate(text);
        }

        internal void Validate(string text)
        {
            Plain(text);
            Require(WorkbenchScript.Tokens(text).SequenceEqual(tokens),
                "变量、占位符和分段指令必须逐字保留，顺序不能改变。");
            int cursor = 0;
            foreach (string token in tokens)
            {
                int at = text.IndexOf(token, cursor, StringComparison.Ordinal);
                Require(at >= cursor && SafeRun(text.Substring(cursor, at - cursor)), "正文含有未核对的标签或变量。");
                cursor = at + token.Length;
            }
            Require(SafeRun(text.Substring(cursor)), "正文含有未核对的标签或变量。");
            var after = new DL_DIALOGUE_DATA(text);
            Require(after.segments.Count == original.segments.Count &&
                after.segments.Count == 1 + tokens.Count(t => t.StartsWith("{", StringComparison.Ordinal)),
                "无法按原解析器还原全部分段。");
            for (int i = 0; i < original.segments.Count; i++)
            {
                var prior = original.segments[i];
                var next = after.segments[i];
                Require(prior.startSignal == next.startSignal && prior.appendText == next.appendText &&
                    prior.signalDelay == next.signalDelay && prior.speechSpeed == next.speechSpeed &&
                    float.IsFinite(next.speechSpeed) && float.IsFinite(next.signalDelay) && next.speechSpeed > 0,
                    $"第 {i + 1} 段等待、显字速度或追加方式发生变化。");
                // A leading WA may precede all English text (Yuri 8). A
                // clear, manual append, reset or trailing stop cannot gain or
                // lose a visible segment just because the token survived.
                if (i == 0 && after.segments.Count > 1 && after.segments[1].startSignal == Signal.WA) continue;
                Require(string.IsNullOrWhiteSpace(prior.dialogues) == string.IsNullOrWhiteSpace(next.dialogues),
                    $"第 {i + 1} 段不能增加或移除整段正文。请保留清屏、追加与末尾复位边界。");
            }
        }

        private static bool SafeRun(string run) => run.IndexOfAny(new[] { '$', '<', '>', '{', '}' }) < 0;
    }

    // An edition witness is required even for unchanged repeated sentences.
    // sourceLine is used only to look up a checked immutable row. It is never
    // a locale key. A newly inserted, validated stage cue carries no identity.
    internal static class WorkbenchLocaleOrigins
    {
        internal static void Check(IReadOnlyList<WorkbenchDraft.Row> baseline, IReadOnlyList<Beat> draft,
            Action<Beat> checkStage)
        {
            var owners = new HashSet<int>();
            foreach (var beat in draft)
            {
                var row = beat.Row;
                int line = row.sourceLine;
                if (line == 0)
                {
                    Require(beat.Kind is BeatKind.Command or BeatKind.Wait && beat.Cues.Count == 1 &&
                        beat.Cues[0].Supported && !beat.HasQuote && checkStage != null,
                        $"第 {beat.Index + 1} 行是新增内容。新对白、复制或拆分必须先分配独立身份。");
                    checkStage(beat);
                    continue;
                }
                Require(line > 0 && line <= baseline.Count && owners.Add(line),
                    $"原第 {line} 行的归属重复。不能把同一标识交给副本或拆分后的两句。");
                var prior = baseline[line - 1];
                Require(prior.sourceLine == line && !prior.Changed && prior.original == row.original &&
                    prior.ending == row.ending, $"原第 {line} 行、编码或换行已变化，请重新核对来源。");
            }
            Require(owners.Count == baseline.Count, "发现删除或合并。请先核对停用记录及合并后的身份，原译文保留。");
            Require(draft.Where(b => b.Row.sourceLine > 0).Select(b => b.Row.sourceLine)
                .SequenceEqual(Enumerable.Range(1, baseline.Count)),
                "发现原始行移动。须有可核对的移动记录与目标分支，不能按相同正文重新匹配。");
        }
    }
}
