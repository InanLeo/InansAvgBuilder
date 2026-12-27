using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using COMMANDS;

namespace Goldfish.Narrative.Editor
{
    // All offsets refer to one immutable physical line. Neither neighboring commands nor
    // the parser's unused tokens are reconstructed from their interpreted values.
    internal static class WorkbenchCommandEdit
    {
        public static string Number(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) throw new InvalidOperationException("数值必须是有限数。");
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        private static string Token(object value, CommandToken previous)
        {
            if (value is float f) return Number(f);
            if (value is int n) return n.ToString(CultureInfo.InvariantCulture);
            if (value is bool b) return b ? "true" : "false";
            string text = value as string;
            if (string.IsNullOrWhiteSpace(text) || text.IndexOfAny(new[] { '"', ',', '(', ')', '$', '\n', '\r', '<' }) >= 0 ||
                text.StartsWith("-", StringComparison.Ordinal))
                throw new InvalidOperationException("参数为空或含有当前解析器不能安全处理的符号。");
            return text.Contains(" ") || previous?.Raw.StartsWith("\"") == true ? "\"" + text + "\"" : text;
        }

        // P4 reports a bare -i as unused with no value source. Reuse its exact span
        // only for the reviewed SetLayerMedia spelling. Never guess at alias precedence.
        private static CommandToken EmptyImmediate(Cue cue, ArgumentValue prior)
        {
            var call = cue.Call;
            var aliases = call.Tokens.Where(t => prior.Field.Flags.Contains(t.Text, StringComparer.OrdinalIgnoreCase)).ToArray();
            if (aliases.Length == 0 || (aliases.Length == 1 && aliases[0] == prior.Flag && prior.Supplied))
                return null;
            if (aliases.Length == 1 && aliases[0].Raw == "-i" && !prior.Supplied && prior.Source == null &&
                call.UnusedFlags.Contains(aliases[0]))
            {
                var flag = aliases[0];
                int end = flag.Column + flag.Length;
                if (call.UnusedFlags.Any(t => t.Column == end + 1 && t.Raw == "-s") &&
                    cue.Source.Text[end - 1] == ' ') return flag;
            }
            throw new InvalidOperationException("立即完成参数的别名重复或位置不明确，请核对原文中的 -i 和 -immediate。");
        }

        public static string Write(WorkbenchCommandAdapter commands, string path, int line, CommandDefinition definition,
            string receiver, bool explicitWait, Dictionary<string, object> requested, Cue original)
        {
            var call = original?.Call;
            var changes = new List<(int start, int length, string replacement)>();
            var extra = new List<string>();
            string name = call?.Name ?? definition.Name;
            string source = original?.Source.Text;
            if (call != null && (!original.Supported || definition != call.Definition ||
                source.Substring(call.Column - 1, call.Raw.Length) != call.Raw))
                throw new InvalidOperationException("指令来源无法核对，请重新选择。");

            if (definition.Targets == TargetKind.Receiver)
            {
                if (string.IsNullOrEmpty(receiver)) throw new InvalidOperationException("请选择角色。");
                if (call == null) name = receiver + "." + name;
                else if (receiver != original.Receiver)
                {
                    name = receiver + name.Substring(original.Receiver.Length);
                    changes.Add((call.Receiver.Column - 1, call.Receiver.Length, receiver));
                }
            }

            foreach (var field in definition.Arguments)
            {
                if (!requested.TryGetValue(field.Name, out var value)) continue;
                var previous = original?.Value(field.Name);
                if (previous != null && Equals(previous.Value, value)) continue;
                if (value == null && previous?.Source == null) continue;
                if (field.ValueType != typeof(object) && value?.GetType() != field.ValueType)
                    throw new InvalidOperationException("参数类型与指令注册信息不符。");
                if (call != null && field.Flags.Count != 0 && call.Tokens.Count(t => field.Flags.Contains(t.Text)) > 1)
                    throw new InvalidOperationException($"指令 {call.Ordinal} · 同一字段有多个参数名，请先核对原文。");
                string token = Token(value, previous?.Source);
                if (original?.Operation == "setlayermedia" && field.Name == "immediate" && previous != null &&
                    EmptyImmediate(original, previous) is CommandToken slot)
                {
                    changes.Add((slot.Column - 1 + slot.Length, 0, " " + token));
                }
                else if (previous?.Source != null)
                {
                    if (previous.Source == previous.Flag)
                        throw new InvalidOperationException("空参数与参数名共享位置，请在原文中核对。");
                    changes.Add((previous.Source.Column - 1, previous.Source.Length, token));
                }
                else
                {
                    if (field.Flags.Count > 0) extra.Add(field.Flags[0]);
                    extra.Add(token);
                }
            }

            string arguments = string.Join(" ", extra);
            if (call == null)
            {
                source = (explicitWait ? "[wait]" : "") + name + "(" + arguments + ")";
            }
            else
            {
                if (call.ExplicitWait != explicitWait)
                {
                    int start = call.NameColumn - 1;
                    if (explicitWait) changes.Add((start, 0, "[wait]"));
                    else changes.Add((start - 6, 6, ""));
                }
                if (extra.Count > 0)
                {
                    int end = call.Column + call.Raw.Length - 2;
                    changes.Add((end, 0, (source[end - 1] == '(' ? "" : " ") + arguments));
                }
                // Replace before inserting at the same offset, e.g. changing receiver and adding a wait.
                foreach (var change in changes.OrderByDescending(c => c.start).ThenByDescending(c => c.length))
                    source = source.Remove(change.start, change.length).Insert(change.start, change.replacement);
            }

            // Legacy positional reads can reassign later fields after an innocuous edit.
            // Prove all effective values, including unedited ones, before admitting the patch.
            var projected = commands.Project(WorkbenchCatalog.Key(path), line, source);
            int index = (call?.Ordinal ?? 1) - 1;
            var check = projected.ElementAtOrDefault(index);
            if (check == null || check.Definition != definition || check.Name != name || check.ExplicitWait != explicitWait ||
                !new Cue(check, source).Supported || (call == null && projected.Count != 1))
                throw new InvalidOperationException("指令不能按原作用域回读，已停止修改。");
            WorkbenchCommandAdapter.InspectFlags(check, call, message => throw new InvalidOperationException(message), _ => { });
            if (call != null)
            {
                var before = commands.Project(WorkbenchCatalog.Key(path), line, original.Source.Text);
                if (before.Count != projected.Count || before.Where((other, i) => i != index && other.Raw != projected[i].Raw).Any())
                    throw new InvalidOperationException("修改会影响同一行的其他指令。");
            }
            foreach (var field in definition.Arguments)
            {
                var after = check.Values.FirstOrDefault(v => v.Field == field);
                var prior = original?.Value(field.Name);
                if (after == null && field.Kind == ArgumentKind.UnlessPreviousFound && !requested.ContainsKey(field.Name)) continue;
                object expected = requested.TryGetValue(field.Name, out var value) ? value : prior?.Value ?? field.DefaultValue;
                if (field.Kind == ArgumentKind.Track && expected is string key && int.TryParse(key, out int channel))
                    expected = channel;
                if (after == null || !Equals(expected, after.Value))
                    throw new InvalidOperationException("旧解析器会改变参数含义，请检查位置参数、负号及重名标记。");
            }
            return source;
        }
    }
}
