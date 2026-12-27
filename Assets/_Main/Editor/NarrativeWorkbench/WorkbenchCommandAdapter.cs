using System;
using System.Collections.Generic;
using System.Linq;
using COMMANDS;
using DIALOGUE;
using DIALOGUE.LogicalLines;

namespace Goldfish.Narrative.Editor
{
    // Only the project catalog knows how commands are registered and bound.
    internal sealed class WorkbenchCommandAdapter
    {
        public readonly CommandCatalog Contracts = CommandCatalog.Create();
        public CommandDefinition Find(string action, bool actor) => actor
            ? Contracts.Find(CommandManager.DATABASE_CHARACTERS_BASE, action) ??
              Contracts.Find(CommandManager.DATABASE_CHARACTERS_SPRITE, action)
            : Contracts.Find("", action);

        public bool Registered(string receiver, string name) => Find(name, receiver.Length != 0) != null;

        public IReadOnlyList<CommandProjection> Project(string resource, int line, string source) =>
            Contracts.Project(resource, line, source);

        internal static LogicProjection ProjectLogic(DialogueSourceEdition source, IReadOnlyList<string> rows, int header) =>
            CommandCatalog.ProjectLogic(source.ResourceKey, source.Locale, source.RawVersion, source.ExecutionVersion, rows, header);

        public bool Unregistered(CommandProjection call)
        {
            if ((call.Issues & CommandIssue.Unknown) != 0) return true;
            if ((call.Issues & CommandIssue.Dynamic) == 0 || string.IsNullOrEmpty(call.Name)) return false;
            // Dynamic binding exits before name resolution. Ask the same catalog
            // to resolve just the parsed name, without evaluating any argument.
            var names = Project(call.Resource, call.Line, call.Name + "()");
            return names.Count == 1 && (names[0].Issues & CommandIssue.Unknown) != 0;
        }

        // P4 identifies the failure. Ask the actual parameter reader which
        // repeated tokens are flags. Duplicate values (including negative
        // coordinates) must never be presented as a parameter collision.
        private static string DuplicateSites(CommandProjection call)
        {
            if (call.Definition == null) return "";
            int skip = Math.Max(0, call.Definition.LookupStart - (call.Receiver != null ? 1 : 0));
            var sites = new List<string>();
            foreach (var group in call.Tokens.Skip(skip).GroupBy(t => t.Text, StringComparer.Ordinal).Where(g => g.Count() > 1))
            {
                try { _ = new CommandParameters(new[] { group.Key, group.Key }); }
                catch (ArgumentException)
                {
                    sites.Add($"{group.Key}（第 {string.Join("、", group.Select(t => t.Column))} 列）");
                }
            }
            return string.Join("、", sites);
        }

        private static IEnumerable<(CommandToken token, string spelling, CommandToken effective)> Ignored(CommandProjection call)
        {
            foreach (var flag in call.UnusedFlags)
            {
                // Negative coordinates are read positionally. Only suppress the
                // marker if this field actually consumed the following token.
                if (call.Values.Any(v => v.Source != null && v.Field.Flags.Contains(flag.Text) &&
                    v.Source.Column == flag.Column + flag.Length + 1 && v.Source.Text.StartsWith("-"))) continue;
                var other = call.Values.FirstOrDefault(v => v.Field.Flags.Contains(flag.Text))?.Flag;
                var next = call.Tokens.FirstOrDefault(t => t.Column > flag.Column);
                string spelling = flag.Raw;
                if (next != null && !call.UnusedFlags.Contains(next) && !call.Values.Any(v => v.Flag == next))
                    spelling = call.Raw.Substring(flag.Column - call.Column, next.Column + next.Length - flag.Column);
                yield return (flag, spelling, other);
            }
        }

        // A pre-existing unused spelling can survive another field edit only
        // at the same command ordinal with the same winning alias. Do not match
        // by warning count, another row or another copy of the command.
        internal static void InspectFlags(CommandProjection call, CommandProjection original,
            Action<string> error, Action<string> warning, int? originalLine = null)
        {
            bool same = original != null && original.Line == (originalLine ?? call.Line) &&
                original.Resource == call.Resource && original.Ordinal == call.Ordinal &&
                original.Definition == call.Definition && original.Name == call.Name;
            string Location(bool inherited) => $"{(inherited ? "原稿已有" : "本次新增或改变")} · 第 {call.Line} 行 · 指令 {call.Ordinal} · {call.Name} · ";
            if ((call.Issues & CommandIssue.DuplicateFlag) != 0)
            {
                bool inherited = same && original.Raw == call.Raw;
                string positions = DuplicateSites(call);
                string message = Location(inherited) + "参数名重复" + (positions.Length > 0 ? " " + positions : "") +
                    "。无法判断设计意图，保留原文。请核对后手动修正。";
                // Keep the existing strict block for any changed duplicate call.
                (inherited ? warning : error)(message);
                return;
            }
            if ((call.Issues & CommandIssue.UnusedFlag) == 0 ||
                (call.Issues & (CommandIssue.Malformed | CommandIssue.Dynamic | CommandIssue.Unsupported)) != 0) return;
            var prior = same ? Ignored(original).Select(x => (x.spelling, x.effective?.Raw)).ToList() : null;
            foreach (var (token, spelling, active) in Ignored(call))
            {
                bool inherited = prior?.Remove((spelling, active?.Raw)) == true;
                string why = $"未读取 {spelling}（第 {token.Column} 列）。";
                if (active != null) why += $"实际采用 {active.Raw}（第 {active.Column} 列）。";
                if (token.Text == "-s" && (call.Name.Equals("SetLayerMedia", StringComparison.OrdinalIgnoreCase) ||
                    call.Name.Equals("ClearLayerMedia", StringComparison.OrdinalIgnoreCase)))
                {
                    var speed = call.Values.FirstOrDefault(v => v.Field.Name == "speed");
                    why += "图层速度只读取 -spd 或 -speed。";
                    if (speed?.Value is float current)
                        why += $"当前{(speed.Supplied ? "速度" : "默认速度")}为 {current.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}。";
                }
                (inherited ? warning : error)(Location(inherited) + why + (inherited ? "原文保留。" : "修复前不能导出副本。"));
            }
        }

        public Cue Describe(CommandProjection call, string raw, WorkbenchCatalog catalog, string path,
            Action<string> error, Action<string> warning, Func<CommandProjection, bool> preserved = null,
            CommandProjection original = null, int? originalLine = null)
        {
            var cue = new Cue(call, raw);
            string location = $"第 {call.Column} 列 · {cue.Name} · ";
            void Report(CommandIssue flag, string reason, bool opaque = false)
            {
                if ((call.Issues & flag) == 0) return;
                (opaque ? warning : error)(location + reason);
            }

            Report(CommandIssue.Malformed, "括号、引号或分隔符无法解析。");
            Report(CommandIssue.DiscardedTerminator, "旧解析器会丢弃末尾字符，请核对右括号。");
            if (Unregistered(call))
            {
                string source = $"指令 {call.Ordinal} · 第 {call.NameColumn} 列 · {cue.Name}";
                if (preserved?.Invoke(call) == true)
                    warning($"原稿已有 · {source} 未注册，导出副本时保留原文。");
                else error($"本次新增 · {source} 未注册。请核对名称或还原，修复前无法导出副本。");
            }
            InspectFlags(call, original, error, warning, originalLine);
            Report(CommandIssue.Dynamic, "参数依赖运行时，不能静态求值。", true);
            Report(CommandIssue.MissingInput, "缺少必需参数。");
            Report(CommandIssue.EmptyTargets, "角色列表为空。");
            Report(CommandIssue.InvalidDirect, "参数类型不符。");
            if ((call.Issues & CommandIssue.Unsupported) != 0 &&
                (call.Issues & (CommandIssue.Dynamic | CommandIssue.Malformed)) == 0)
                warning(location + "本行没有可安全读取的参数，保留原文。");
            if (cue.Supported) cue.Inspect(catalog, path, error, warning);
            return cue;
        }

        public Cue ValidateOne(string path, int line, string text, WorkbenchCatalog catalog)
        {
            var calls = Project(WorkbenchCatalog.Key(path), line, text);
            if (calls.Count != 1 || calls[0].Raw.Trim() != text.Trim())
                throw new InvalidOperationException("只能插入一条完整指令。");
            void Reject(string message) => throw new InvalidOperationException(message);
            var cue = Describe(calls[0], text, catalog, path, Reject, Reject);
            if (!cue.Supported) Reject("此指令无法通过注册检查。");
            return cue;
        }
    }
}
