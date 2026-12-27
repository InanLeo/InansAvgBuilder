using System;
using System.Globalization;
using System.IO;
using System.Linq;
using DIALOGUE.LogicalLines;
using UnityEditor;
using UnityEngine;

namespace Goldfish.Narrative.Editor
{
    public sealed partial class NarrativeWorkbenchWindow
    {
        private string LogicIssue()
        {
            if (!WorkbenchLogic.Locked(Current.Kind)) return null;
            if (inspector == Raw) return "逻辑原文只读，请在“属性”中修改已核验的字段。";
            var p = fields.Logical;
            if (p == null || p.Diagnostic != null) return WorkbenchLogicSource.Problem(p?.Diagnostic);
            if (!fields.Writable) return "此行没有可安全改写的字段。";
            return catalog.LogicProblem(draft, Current.Kind == BeatKind.Condition ? script.Flow.Containing(selected) : null);
        }

        private void DrawLogicFields()
        {
            LogicProjection p = fields.Logical;
            if (p.Diagnostic == null)
                EditorGUILayout.LabelField(WorkbenchLogicSource.Location(p), EditorStyles.wordWrappedMiniLabel);
            if (fields.Tokens == null || fields.Tokens.Length != fields.Controls.Length)
            {
                EditorGUILayout.HelpBox("输入与当前字段不符，请重置输入。", MessageType.Warning);
                return;
            }
            for (int n = 0; n < fields.Controls.Length; ++n)
            {
                var f = fields.Controls[n];
                string name = WorkbenchLogicSource.Name(f, p);
                string source = $"第 {f.Line} 行 · 第 {f.Column} 列（UTF-16）  {f.Raw}";
                if (f.Kind == LogicValue.Variable)
                {
                    source += $"\n变量库 {f.Database} · 键 {f.Key}";
                    if (f.AssignedType != LogicValue.Unknown) source += "\n赋值类型仅依据本行常量。";
                }
                if (!f.Writable || p.Diagnostic != null)
                {
                    using (new EditorGUI.DisabledScope(true))
                        EditorGUILayout.TextField(Tip(name, source), f.Raw);
                    if (p.Diagnostic == null)
                        EditorGUILayout.LabelField(WorkbenchLogicSource.Problem(f.Diagnostic), EditorStyles.wordWrappedMiniLabel);
                    continue;
                }
                string token = fields.Tokens[n] ?? "";
                if (f.Kind == LogicValue.Operator)
                {
                    int current = fields.OperatorIndex(n);
                    if (current < 0)
                    {
                        EditorGUILayout.HelpBox("运算符与当前条件不符，请重置输入。", MessageType.Warning);
                        continue;
                    }
                    EditorGUILayout.LabelField(Tip(name + "  ·  Alt+[ / Alt+]", source));
                    var choices = f.AllowedOperators.Select(v => Tip(v, "仅切换本条件允许的运算符。点击“应用到草稿”后生效。")).ToArray();
                    int pick = GUILayout.Toolbar(current, choices, EditorStyles.miniButton, GUILayout.Width(inspectorWidth));
                    if (fields.PickOperator(n, pick)) GUI.changed = true;
                }
                else if (f.Kind == LogicValue.Boolean)
                {
                    bool.TryParse(token, out bool old);
                    bool value = EditorGUILayout.Toggle(Tip(name + " · 布尔", source), old);
                    if (old != value) fields.Tokens[n] = value ? "true" : "false";
                }
                else if (f.Kind == LogicValue.Integer)
                {
                    int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out int old);
                    int value = EditorGUILayout.IntField(Tip(name + " · 整数", source), old);
                    if (old != value) fields.Tokens[n] = value.ToString(CultureInfo.InvariantCulture);
                }
                else
                {
                    bool quoted = f.Role is LogicRole.Left or LogicRole.Right or LogicRole.Value;
                    string old = quoted && token.Length >= 2 ? token.Substring(1, token.Length - 2) : token;
                    string value = EditorGUILayout.TextField(Tip(name, source), old);
                    if (value != old) fields.Tokens[n] = quoted ? "\"" + value + "\"" : value;
                }
            }
        }

        // Use the same entry point from the native inspection driver. The
        // selected field belongs to the current draft and cannot retarget a row.
        internal void EditLogic(LogicRole role, string rawValue)
        {
            if (pending || stale || ReadOnlyFlow || !fields.Writable || inspector != Properties)
                throw new InvalidOperationException(LogicIssue() ?? "请先选择可编辑的逻辑字段。");
            int n = Array.FindIndex(fields.Controls, f => f.Role == role && f.Writable);
            if (n < 0) throw new InvalidOperationException("此字段只读。");
            fields.Tokens[n] = rawValue;
            Apply(Properties);
        }

        private void ApplyLogic()
        {
            string problem = LogicIssue();
            if (problem != null) throw new InvalidOperationException(problem);
            if (stale || !draft.Current || script.Revision != draft.Revision || !draft.CanEdit ||
                inspector != Properties || AdjustingPlate || EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling || EditorApplication.isUpdating || WorkbenchExchange.IsReceiver)
                throw new InvalidOperationException("请在创作工程重新核对原稿、输入和草稿版本。");

            var current = new WorkbenchScript(draft, catalog);
            if (current.Reading?.Reviewed == null || current.Reading.Proof != script.Reading?.Proof ||
                current.Logical == null || current.Version != script.Version)
                throw new InvalidDataException("原稿、解码或导入文本已变化。保留输入，请重新核对。");
            var edit = fields.Rewrite(current.Logical, current.Revision);
            var copy = draft.Candidate(selected, edit.row, false);
            try
            {
                copy.Rows[selected].logicProof = edit.proof;
                var checkedDraft = new WorkbenchScript(copy, catalog);
                if (checkedDraft.Blocked)
                    throw new InvalidDataException(checkedDraft.Issues.First(i => i.Blocking).Message);
                if (copy.Changed) WorkbenchReviewArchive.InspectChanges(checkedDraft, false);
                if (!draft.Current || draft.Revision != current.Revision || script.Revision != draft.Revision)
                    throw new InvalidOperationException(WorkbenchLogicSource.Problem("stale-source"));
                CommitRow(edit.row, false, logicProof: edit.proof);
            }
            finally { DestroyImmediate(copy); }
        }
    }
}
