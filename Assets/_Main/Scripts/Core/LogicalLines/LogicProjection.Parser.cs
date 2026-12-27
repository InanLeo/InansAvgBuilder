using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using static DIALOGUE.LogicalLines.LogicalLineUtilities.Encapsulation;
using static DIALOGUE.LogicalLines.LogicalLineUtilities;

namespace DIALOGUE.LogicalLines
{
    public sealed partial class LogicProjection
    {
        // Physical adjacency and effective parent return differ at the end of a nested arm.
        // Never present the next sibling's marker as an executable continuation.
        private string Visit(int first, int limit, int? fallback, int? fallbackNonBlank, List<LogicAddress> path)
        {
            if (path.Count > 32) return "nesting-limit";
            for (int i = first; i < limit; i++)
            {
                string raw = source[i], trimmed = raw.Trim();
                if (IsEncapsulationStart(raw) || IsEncapsulationEnd(raw) || trimmed == "else" || trimmed.StartsWith("-"))
                    return "orphan-structure";
                bool selected = HeaderLine == i + 1;
                bool choice = Keyword(trimmed, ChoiceKeyword);
                bool conditional = trimmed.StartsWith(IfKeyword, StringComparison.Ordinal);
                if (!selected && !choice && !conditional) continue;

                var node = selected ? this : new LogicProjection(ResourceKey, Locale, RawVersion, ExecutionVersion, source, i + 1);
                int end = i;
                if (choice || conditional)
                {
                    node.Kind = choice ? LogicKind.Choice : LogicKind.Condition;
                    string error = node.Block(i, limit, out end);
                    if (error != null) return error;
                    if (conditional && path.Count != 0) return "nested-condition-offset";
                }
                else if (Keyword(trimmed, InputKeyword)) node.Kind = LogicKind.Input;
                else if (trimmed.StartsWith("$")) node.Kind = LogicKind.Assignment;
                else continue;

                if (choice || node.Kind == LogicKind.Input)
                {
                    node.Prompt(i);
                    if (node.Diagnostic != null) return node.Diagnostic;
                }
                if (selected)
                {
                    Parents = Array.AsReadOnly(path.ToArray());
                    AfterBlockLine = end + 1 < source.Length ? end + 2 : (int?)null;
                    ReturnLine = end + 1 < limit ? AfterBlockLine : fallback;
                    NextNonBlankLine = Next(end + 1, limit, fallbackNonBlank);
                    if (conditional || Kind == LogicKind.Assignment) ExpressionFields(i, conditional);
                }

                foreach (var arm in node.arms)
                {
                    if (arm.Lines.Count == 0) continue;
                    int? resume = end + 1 < limit ? end + 2 : fallback;
                    path.Add(new LogicAddress(i + 1, arm, resume));
                    string error = Visit(arm.Lines[0] - 1, arm.Lines[arm.Lines.Count - 1],
                        resume, Next(end + 1, limit, fallbackNonBlank), path);
                    path.RemoveAt(path.Count - 1);
                    if (error != null) return error;
                }
                i = end;
            }
            return null;
        }

        private static readonly string ChoiceKeyword = new LL_Choice().keyword;
        private static readonly string InputKeyword = new LL_Input().keyword;
        private static readonly string IfKeyword = new LL_Condition().keyword;

        private static bool Keyword(string text, string word) => text.StartsWith(word, StringComparison.OrdinalIgnoreCase)
            && (text.Length == word.Length || text[word.Length] == '"' || char.IsWhiteSpace(text[word.Length]));

        private int? Next(int start, int limit, int? fallback)
        {
            for (int i = start; i < limit; i++)
                if (!string.IsNullOrWhiteSpace(source[i])) return i + 1;
            return fallback;
        }

        private bool Body(int header, int limit, bool full, out EncapsulatedData data)
        {
            data = default;
            if (header + 2 >= limit || source[header + 1].Trim() != "{") return false;
            data = ReadBlock(source, header, full);
            return data.endingIndex > header + 1 && data.endingIndex < limit &&
                source[data.endingIndex].Trim() == "}" &&
                (full || data.parentIndices.Count == data.endingIndex - header - 2);
        }

        private string Block(int i, int limit, out int end)
        {
            end = i;
            bool choice = Kind == LogicKind.Choice;
            if (!Body(i, limit, choice, out var data)) return "unverified-block";
            end = data.endingIndex;
            if (!choice)
            {
                arms.Add(new LogicArm(LogicBranch.If, 0, i, null, data.parentIndices));
                if (end + 1 < limit && source[end + 1].Trim() == "else")
                {
                    if (!Body(end + 1, limit, false, out var other)) return "unverified-else";
                    arms.Add(new LogicArm(LogicBranch.Else, 1, end + 1, null, other.parentIndices));
                    end = other.endingIndex;
                }
                else arms.Add(new LogicArm(LogicBranch.Else, 1, null, null, Array.Empty<int>()));
                return null;
            }

            int expected = i + 2;
            foreach (var (marker, title, body) in LL_Choice.ProjectOptions(data))
            {
                if (marker != expected || marker >= end || string.IsNullOrWhiteSpace(title) ||
                    !body.SequenceEqual(Enumerable.Range(marker + 1, body.Count))) return "ambiguous-option";
                string row = source[marker];
                int offset = row.IndexOf('-') + 1;
                if (offset == 0 || row.Substring(offset).TrimEnd() != title) return "option-span";
                var field = new LogicField(marker, offset, title, LogicRole.Label, LogicValue.String, TextLock(title));
                if (arms.Any(a => a.Label.Raw.Trim() == title.Trim())) return "duplicate-option";
                fields.Add(field);
                arms.Add(new LogicArm(LogicBranch.Choice, arms.Count, marker, field, body));
                expected = marker + 1 + body.Count;
            }
            return expected == end && arms.Count != 0 ? null : "missing-option";
        }

        private static string TextLock(string text) =>
            string.IsNullOrWhiteSpace(text) || text.IndexOfAny(new[] { '$', '<', '>', '{', '}', '"', '\\', '\uFFFD' }) >= 0 ||
            text.Any(char.IsControl) ? "dynamic-or-escaped-text" : null;

        private void Prompt(int i)
        {
            string row = source[i];
            int start = row.IndexOf('"'), close = row.LastIndexOf('"');
            var (speaker, prompt, commands) = DialogueParser.RipConent(row);
            if (start < 0 || close <= start || row.Substring(close + 1).Trim().Length != 0 ||
                row.Substring(start + 1, close - start - 1) != prompt || !string.IsNullOrWhiteSpace(commands) ||
                speaker.ToLower() != (Kind == LogicKind.Choice ? ChoiceKeyword : InputKeyword))
            {
                Diagnostic = "unverified-prompt";
                return;
            }
            fields.Insert(0, new LogicField(i, start + 1, prompt, LogicRole.Prompt, LogicValue.String, TextLock(prompt)));
        }

        private static bool Variable(string text)
        {
            if (!Regex.IsMatch(text, @"\A" + VariableStore.REGEX_VARIABLE_IDS + @"\z")) return false;
            string[] parts = text.TrimStart('!', VariableStore.VARIABLE_ID).Split(VariableStore.DATABASE_VARIABEL_RELATIONAL_ID);
            return parts.Length <= 2 && parts.All(p => p.Length > 0);
        }

        // A deliberately narrower set than the runtime. In particular, do not infer types for
        // injected values, culture-dependent floats, arithmetic or quoted interpolation.
        private static LogicValue Value(string token)
        {
            if (Variable(token)) return LogicValue.Variable;
            if (Regex.IsMatch(token, @"\A[0-9]+\z") && int.TryParse(token, out _)) return LogicValue.Integer;
            if (bool.TryParse(token, out _)) return LogicValue.Boolean;
            if (token.Length >= 2 && token[0] == '"' && token[token.Length - 1] == '"' &&
                TextLock(token.Substring(1, token.Length - 2)) == null) return LogicValue.String;
            return LogicValue.Opaque;
        }

        private void Opaque(int offset, string raw, string problem)
        {
            Diagnostic = problem;
            fields.Add(new LogicField(HeaderLine - 1, offset, raw, LogicRole.Expression, LogicValue.Opaque, problem));
            // Preserve lexical references even in locked expressions. Never take a valid-looking
            // prefix of a multi-level key as an independent, resolvable variable.
            if (raw.TrimStart().StartsWith("#")) return;
            foreach (Match match in Regex.Matches(raw, VariableStore.REGEX_VARIABLE_IDS))
            {
                int end = match.Index + match.Length;
                if (!Variable(match.Value) || (match.Index > 0 && raw[match.Index - 1] == VariableStore.VARIABLE_ID) ||
                    (end < raw.Length && (char.IsLetterOrDigit(raw, end) || char.IsSurrogate(raw[end])))) continue;
                fields.Add(new LogicField(HeaderLine - 1, offset + match.Index, match.Value, LogicRole.Reference,
                    LogicValue.Variable, problem, use: LogicUse.Lexical));
            }
        }

        private void Operand(int offset, string raw, LogicRole role, LogicValue assigned = LogicValue.Unknown, string op = null)
        {
            var kind = Value(raw);
            LogicUse use = role == LogicRole.Target ? op == "=" ? LogicUse.Write : LogicUse.ReadWrite :
                kind == LogicValue.Variable ? LogicUse.Read : LogicUse.None;
            fields.Add(new LogicField(HeaderLine - 1, offset, raw, role, kind,
                use == LogicUse.None ? null : use == LogicUse.Write ? "variable-name" : "unresolved-variable",
                use: use, assigned: assigned));
        }

        private void ExpressionFields(int i, bool conditional)
        {
            string row = source[i], text = row.Trim();
            if (conditional)
            {
                if (!LL_Condition.TryProjectExpression(row, out text))
                {
                    Opaque(0, row, "condition-syntax");
                    return;
                }
            }
            else if (!new LL_Operator().Matches(new DialogueLine(row, null, null, null)))
            {
                Opaque(0, row, "assignment-syntax");
                return;
            }
            int offset = row.IndexOf(text, conditional ? row.IndexOf('(') + 1 : 0, StringComparison.Ordinal);
            var parts = Regex.Split(text, conditional ? Conditions.REGEX_CONDITIONAL_OPEATORS : Expression.REGEX_ARITHMATIC);
            if (parts.Length == 1 && conditional && Value(text) is LogicValue.Variable or LogicValue.Boolean)
            {
                Operand(offset, text, LogicRole.Left);
                return;
            }
            if (parts.Length < 3)
            {
                Opaque(offset, text, "expression-syntax");
                return;
            }
            string left = parts[0].Trim(), op = parts[1], right = parts[2].Trim();
            int opOffset = offset + parts[0].Length;
            int rightOffset = opOffset + op.Length;
            if (!conditional)
            {
                if (!Variable(left) || left.StartsWith("!") || !(op is "=" or "+=" or "-=" or "*=" or "/="))
                {
                    Opaque(offset, text, "assignment-syntax");
                    return;
                }
                LogicValue assigned = op == "=" && parts.Length == 3 && Value(right) != LogicValue.Variable ?
                    Value(right) : LogicValue.Unknown;
                Operand(offset, left, LogicRole.Target, assigned == LogicValue.Opaque ? LogicValue.Unknown : assigned, op);
                fields.Add(new LogicField(i, opOffset, op, LogicRole.Operator, LogicValue.Operator, "assignment-effect", new[] { op }));
                if (parts.Length != 3 || Value(right) == LogicValue.Opaque ||
                    (op != "=" && op != "+=" && Value(right) is LogicValue.Boolean or LogicValue.String) ||
                    (op == "/=" && int.TryParse(right, out int n) && n == 0))
                {
                    Opaque(rightOffset, row.Substring(rightOffset), "opaque-value");
                    return;
                }
            }
            else
            {
                if (parts.Length != 3 || !Comparable(Value(left), op, Value(right)))
                {
                    Opaque(offset, text, "opaque-condition");
                    return;
                }
                Operand(offset, left, LogicRole.Left);
                fields.Add(new LogicField(i, opOffset, op, LogicRole.Operator, LogicValue.Operator,
                    operators: Conditions.OperatorDomain(op)));
            }
            Operand(row.IndexOf(right, rightOffset, StringComparison.Ordinal), right,
                conditional ? LogicRole.Right : LogicRole.Value);
        }

        private static bool Comparable(LogicValue left, string op, LogicValue right)
        {
            if (left == LogicValue.Opaque || right == LogicValue.Opaque) return false;
            if (op is "==" or "!=") return true;
            var required = op is "&&" or "||" ? LogicValue.Boolean : LogicValue.Integer;
            return (left == required || left == LogicValue.Variable) && (right == required || right == LogicValue.Variable);
        }
    }
}
