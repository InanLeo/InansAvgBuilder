using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Sirenix.OdinInspector;
using DIALOGUE.LogicalLines;
using UnityEngine;

namespace Goldfish.Narrative.Editor
{
    // Odin edits a detached proposal. Only an explicit apply command can change the undo target.
    [Serializable]
    internal sealed class LineFields
    {
        private readonly Beat beat;
        private readonly string input;
        private readonly string[] speakers;
        private readonly int speakerStart = -1;
        private readonly int speakerLength;
        private bool HasSpeaker => speakerStart >= 0 && Parts == null;
        private bool Speech => beat.HasQuote && beat.Kind == BeatKind.Speech;
        private bool WholeBody => Speech && Parts == null;
        internal readonly WorkbenchSpeechParts Parts;
        [HideInInspector] public string[] Spoken;
        internal readonly LogicProjection Logical;
        internal readonly LogicField[] Controls;
        [HideInInspector] public string[] Tokens;
        [HideInInspector] public string InputKey;
        internal bool Writable => Logical != null && Logical.Diagnostic == null && Controls.Any(f => f.Writable);
        public bool Available => Speech || Writable;

        [ShowIf(nameof(HasSpeaker)), LabelText("说话角色"), ValueDropdown(nameof(speakers))]
        public string Speaker;

        [ShowIf(nameof(WholeBody)), LabelText("正文"), MultiLineProperty(4)]
        [Tooltip("保留分段、变量与标签。引号请沿用原稿中的转义写法。")]
        public string Dialogue;

        public LineFields(WorkbenchScript script, Beat selected)
            : this(selected, script.Catalog.Speakers, script.Logical, script.Flow, script.Revision,
                WorkbenchSpeechParts.For(script, selected)) { }

        internal LineFields(Beat selected, IEnumerable<string> availableSpeakers,
            WorkbenchLogicSource source = null, WorkbenchFlow flow = null, int revision = 0,
            WorkbenchSpeechParts parts = null)
        {
            beat = selected;
            input = selected.Text;
            Logical = source?.Project(selected, flow);
            Controls = WorkbenchLogicSource.Fields(Logical, beat.Index + 1);
            if (Logical != null)
            {
                Tokens = Controls.Select(f => f.Raw).ToArray();
                InputKey = source.InputKey(beat.Index + 1, Logical.HeaderLine, revision);
            }
            if (Speech)
            {
                Parts = parts;
                if (parts != null)
                {
                    Spoken = parts.Copy();
                    InputKey = parts.Origin;
                }
                else Dialogue = beat.Text.Substring(beat.OpenQuote + 1, beat.CloseQuote - beat.OpenQuote - 1);
                if (beat.Kind == BeatKind.Speech && beat.Arms.Count == 0 && beat.Parsed?.speakerData != null)
                {
                    var data = beat.Parsed.speakerData;
                    Speaker = data.charName;
                    speakerStart = beat.Text.IndexOf(data.rawData, StringComparison.Ordinal) +
                                   (data.makeCharacterEnter ? "enter ".Length : 0);
                    speakerLength = Speaker.Length;
                    speakers = availableSpeakers.Append(Speaker).Distinct().ToArray();
                }
            }
        }

        // The strip and keyboard both edit the detached token from the same
        // projected domain. A missing selection is stale, never a default.
        internal int OperatorIndex(int field)
        {
            if (Logical?.Kind != LogicKind.Condition || !Writable || Tokens?.Length != Controls.Length ||
                field < 0 || field >= Controls.Length) return -1;
            var control = Controls[field];
            if (control.Kind != LogicValue.Operator || !control.Writable) return -1;
            for (int i = 0; i < control.AllowedOperators.Count; ++i)
                if (control.AllowedOperators[i] == Tokens[field]) return i;
            return -1;
        }

        internal bool PickOperator(int field, int pick)
        {
            int old = OperatorIndex(field);
            if (old < 0 || old == pick || pick < 0 || pick >= Controls[field].AllowedOperators.Count) return false;
            Tokens[field] = Controls[field].AllowedOperators[pick];
            return true;
        }

        internal bool StepOperator(int step)
        {
            if (step != 1 && step != -1) return false;
            int field = Array.FindIndex(Controls, f => f.Kind == LogicValue.Operator);
            int old = OperatorIndex(field);
            if (old < 0) return false;
            int count = Controls[field].AllowedOperators.Count;
            return PickOperator(field, (old + step + count) % count);
        }

        internal (string row, string proof) Rewrite(WorkbenchLogicSource current, int revision)
        {
            if (!Writable || current == null) throw new InvalidOperationException(WorkbenchLogic.Reason);
            return current.Prepare(Logical, beat.Index + 1, revision, InputKey, Tokens);
        }

        internal void SetBody(string body)
        {
            if (Parts == null) { Dialogue = body; return; }
            var values = new DIALOGUE.DL_DIALOGUE_DATA(body).segments.Select(s => s.dialogues).ToArray();
            if (Parts.Build(values, InputKey) != body) throw new InvalidOperationException("分段或等待标记已变化。");
            Spoken = values;
        }

        public string Build()
        {
            if (WorkbenchLogic.Locked(beat.Kind)) throw new InvalidOperationException(WorkbenchLogic.Reason);
            if (!Speech) return input;
            if ((Parts == null) != (Spoken == null || Spoken.Length == 0))
                throw new InvalidOperationException("正文输入与当前分段不符，请重新选择。");
            string body = Parts == null ? Dialogue : Parts.Build(Spoken, InputKey);
            if (string.IsNullOrWhiteSpace(body) || Regex.IsMatch(body, @"(?<!\\)""") || body.EndsWith("\\"))
                throw new InvalidOperationException("请填写正文，并对英文双引号进行转义。");
            string value = input.Substring(0, beat.OpenQuote + 1) + body + input.Substring(beat.CloseQuote);
            return HasSpeaker ? value.Remove(speakerStart, speakerLength).Insert(speakerStart, Speaker) : value;
        }
    }
}
