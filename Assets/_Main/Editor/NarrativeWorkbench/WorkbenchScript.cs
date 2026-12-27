using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using COMMANDS;
using DIALOGUE;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Goldfish.Narrative.Editor
{
    internal enum BeatKind { Blank, Note, Raw, Speech, Command, Wait, Choice, Option, Condition, Else, Variable, Block, Load, End, Input }

    internal sealed class Beat
    {
        private static readonly string[] Labels =
            { "空行", "注释", "原文", "对白", "指令", "等待", "选择", "选项", "条件", "否则", "变量", "区块", "章节", "结束", "输入" };
        public readonly WorkbenchDraft.Row Row;
        public readonly int Index;
        public readonly List<Cue> Cues = new();
        public readonly List<int> Arms = new();
        public BeatKind Kind;
        public DialogueLine Parsed;
        public int OpenQuote = -1, CloseQuote = -1;
        public string Text => Row.text;
        public string Label => Labels[(int)Kind];
        public string Speaker => Kind == BeatKind.Speech ? Parsed?.speakerData?.displayName ?? "" : "";
        public string Summary => Kind == BeatKind.Speech ? Parsed.dialoguesData.rawData : Text.Trim();
        public bool HasQuote => OpenQuote >= 0 && CloseQuote > OpenQuote;
        public bool Structural => Kind is BeatKind.Condition or BeatKind.Choice or BeatKind.Else or BeatKind.Option or BeatKind.Block;
        public string Target => Cues.FirstOrDefault(c => c.Operation == "load")?.Target;

        public Beat(WorkbenchDraft.Row row, int index)
        {
            Row = row;
            Index = index;
        }
    }

    internal sealed class Cue
    {
        public readonly CommandProjection Call;
        public readonly (string Resource, int Line, int Order, string Text) Source;
        public readonly string Name, Receiver, Operation;
        public readonly string[] Arguments;
        public readonly bool Blocking;
        public string Panel, Key, Target, Blend;
        public bool Immediate, Enabled, Loop, Smooth;
        public int Layer, Channel;
        public float Speed = 1, Amount = 1;
        public Vector2 Position;
        public string AssetPath;
        public Texture2D Mask;
        public Object Asset => AssetPath == null ? null : UnityEditor.AssetDatabase.LoadMainAssetAtPath(AssetPath);
        public readonly bool Supported;
        public bool Audio => Operation is "playsong" or "playambience" or "playsfx" or "playvoice";
        public bool Sound => Audio || Operation is "stopsong" or "stopambience" or "stopsfx" or "stopvoice";
        public bool Media => Operation is "setlayermedia" or "clearlayermedia";
        public bool Memory => Operation is "showmemory" or "hidememory" or "togglememory";
        public bool Effect => Operation is "togglecrt" or "togglememory" or "showmemory" or "hidememory" or "facedarken";
        public bool Track => Audio || Effect || Media || Operation.StartsWith("stop", StringComparison.Ordinal);

        public Cue(CommandProjection call, string raw)
        {
            Call = call;
            Name = call.Name ?? "未解析";
            Source = (call.Resource, call.Line, call.Ordinal, raw);
            Receiver = call.Receiver?.Text ?? "";
            Operation = (call.Definition?.Name ?? Name.Substring(Name.LastIndexOf('.') + 1)).ToLowerInvariant();
            Arguments = call.Tokens.Select(t => t.Text).ToArray();
            Blocking = call.Wait;
            Supported = call.Definition != null && (call.Issues & ~(CommandIssue.ReceiverUnverified |
                CommandIssue.TargetsUnverified | CommandIssue.UnusedFlag)) == 0;
        }

        public ArgumentValue Value(string key) => Call.Values.FirstOrDefault(v => v.Field.Name == key);
        public T Get<T>(string key) => Value(key)?.Value is T value ? value : default;

        public void Inspect(WorkbenchCatalog catalog, string source, Action<string> error, Action<string> warning)
        {
            Layer = Get<int>("layer");
            Speed = Get<float>("speed");
            Immediate = Get<bool>("immediate") || Operation == "setposition";
            Enabled = Get<bool>("enabled");
            if (Media)
            {
                Panel = Get<string>("panel");
                if (Operation == "setlayermedia")
                {
                    Key = Get<string>("media");
                    if (!string.IsNullOrEmpty(Key)) AssetPath = catalog.MediaPath(Key);
                    if (AssetPath == null) error("找不到画面资源 · " + Key);
                }
                Blend = Get<string>("blend");
                if (!string.IsNullOrEmpty(Blend))
                {
                    Mask = catalog.Resource<Texture2D>(FilePaths.resources_blendTextures + Blend);
                    if (!Mask) error("缺少转场遮罩 · " + Blend);
                }
                if (!new[] { "background", "cinematic", "foreground" }.Contains(Panel?.ToLowerInvariant()))
                    error("未找到演出面板 · " + Panel);
                if (Layer < (Operation == "setlayermedia" ? 0 : -1) || (!Immediate && !(Speed > 0)))
                    error("请检查图层编号及转场速度。");
                return;
            }
            if (Audio)
            {
                Key = Get<string>("song") ?? Get<string>("ambience") ?? Get<string>("key");
                Channel = Get<int>("channel");
                Amount = Get<float>("volume");
                Loop = Get<bool>("loop");
                if (!string.IsNullOrEmpty(Key))
                    AssetPath = catalog.AssetPath<AudioClip>(WorkbenchCatalog.AudioRoot(Operation), Key);
                if (AssetPath == null) error("找不到音频 · " + Key);
                return;
            }
            switch (Operation)
            {
                case "load":
                    Key = Get<string>("file");
                    Target = catalog.LoadTarget(source, Key);
                    if (Target == null) error("目标剧本或对应语言缺失 · " + Key);
                    if (Target == source) warning("章节跳转回当前剧本，请检查循环。");
                    break;
                case "wait":
                    Amount = Get<float>("time");
                    if (!(Amount >= 0) || float.IsInfinity(Amount)) error("等待时间必须为非负的秒数。");
                    if (!Blocking) warning("此拼写不会阻塞后续指令。需要等待时请使用小写 wait。");
                    break;
                case "createcharacter":
                    Key = Get<string>("actor");
                    if (string.IsNullOrWhiteSpace(Key)) error("缺少角色名称。");
                    break;
                case "setposition":
                case "move":
                case "movecharacter":
                    Position = new Vector2(Get<float>("x"), Get<float>("y"));
                    Smooth = Get<bool>("smooth");
                    break;
                case "setscale": Amount = Get<float>("scale"); break;
                case "setpriority": Layer = Get<int>("priority"); break;
                case "setsprite":
                    Key = Get<string>("sprite");
                    if (Layer < 0 || string.IsNullOrEmpty(Key)) error("缺少立绘或图层无效。");
                    break;
                case "hide":
                    if (Receiver == "") warning("全局 hide 在当前版本注册到了显示处理器，请核对原稿。");
                    break;
            }
        }
    }

    internal sealed class WorkbenchScript
    {
        internal readonly struct Issue
        {
            public readonly int Index, Ordinal, Earlier;
            public readonly string Message;
            public readonly bool Blocking;
            public readonly int StopLine, StopOrdinal;
            public Issue(int index, string message, bool blocking, int ordinal = 0, int earlier = 0,
                int stopLine = 0, int stopOrdinal = 0)
            {
                (Index, Message, Blocking, Ordinal, Earlier) = (index, message, blocking, ordinal, earlier);
                (StopLine, StopOrdinal) = (stopLine, stopOrdinal);
            }
        }

        public readonly WorkbenchDraft Draft;
        public readonly WorkbenchCatalog Catalog;
        public readonly List<Beat> Beats = new();
        public readonly List<Issue> Issues = new();
        public readonly WorkbenchFlow Flow;
        internal readonly WorkbenchLogicSource Logical;
        private WorkbenchLogic logic;
        internal WorkbenchLogic Logic => logic ??= new WorkbenchLogic(Beats, Logical, Flow);
        public bool Blocked => Issues.Any(i => i.Blocking);
        public string Version { get; }
        internal WorkbenchSourceReading Reading { get; }
        internal WorkbenchDraftReading Temporary { get; }
        public readonly int Revision;
        private static readonly Regex Quote = new(@"(?<!\\)""");
        private static readonly Regex Placeholder = new(@"!?\$[\w.]+|<(input|time|mainChar|playerLevel)>|\{[^{}]+\}");

        public WorkbenchScript(WorkbenchDraft draft, WorkbenchCatalog catalog)
        {
            Draft = draft;
            Revision = draft.Revision;
            Catalog = catalog;
            var asset = draft.SourcePath.StartsWith("Assets/", StringComparison.Ordinal)
                ? UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(draft.SourcePath) : null;
            if (asset) Version = DialogueSegmentMap.Version(asset);
            for (int i = 0; i < draft.Rows.Count; i++)
            {
                var beat = new Beat(draft.Rows[i], i);
                Beats.Add(beat);
                try
                {
                    Parse(beat);
                    if (beat.Row.Changed && beat.Row.sourceLine > 0) CheckEnvelope(beat);
                }
                catch (Exception e) when (e is ArgumentException or FormatException or IndexOutOfRangeException
                    or OverflowException or InvalidOperationException or NullReferenceException)
                {
                    beat.Kind = BeatKind.Raw;
                    beat.Cues.Clear();
                    Error(beat, "原解析器无法安全读取，检查重复参数、引号和括号。");
                }
            }
            Flow = new WorkbenchFlow(this);
            if (asset) Reading = WorkbenchTextEvidence.Annotate(this, asset);
            if (Reading?.Reviewed != null && Reading.Reviewed.ExecutionVersion == draft.ReviewedSource)
                Logical = WorkbenchLogicSource.Open(Reading, draft.Rows);
            Temporary = WorkbenchDraftReading.Inspect(draft, Reading);
            if (Temporary != null) Issues.AddRange(Temporary.Errors);
            if (draft.SourceProblem != null) Issues.Add(new Issue(0, draft.SourceProblem, false));
            foreach (var changed in Beats.Where(b => b.Row.Changed))
            {
                // Changing a row's apparent kind must never bypass the proof.
                var prior = NonCommand(changed.Row.original.Trim());
                if (WorkbenchLogic.Locked(changed.Kind) || (prior.HasValue && WorkbenchLogic.Locked(prior.Value)) ||
                    !string.IsNullOrEmpty(changed.Row.logicProof))
                {
                    if (Logical == null) Error(changed, WorkbenchLogic.Reason);
                    else
                    {
                        try { Logical.Verify(changed, Flow); }
                        catch (System.IO.InvalidDataException error) { Error(changed, error.Message); }
                    }
                }
                WorkbenchAudioTarget.Inspect(this, changed);
                WorkbenchSpriteReview.CheckReferences(this, changed);
            }
            foreach (var beat in Beats.Where(b => b.Row.Changed && b.Cues.Count >= 2))
                foreach (var write in WorkbenchSpriteWrite.Added(this, beat, beat.Text))
                    Issues.Add(new Issue(beat.Index, write.Message, false, write.Later, write.Earlier));
        }

        internal void Error(Beat beat, string message) => Issues.Add(new Issue(beat.Index, message, beat.Row.Changed));

        private static BeatKind? NonCommand(string line)
        {
            if (line.Length == 0) return BeatKind.Blank;
            if (line.StartsWith("#") || line.StartsWith("//")) return BeatKind.Note;
            if (line is "{" or "}") return BeatKind.Block;
            if (line == "else") return BeatKind.Else;
            if (line.StartsWith("-")) return BeatKind.Option;
            if (line.StartsWith("$")) return BeatKind.Variable;
            if (Regex.IsMatch(line, @"^if\b")) return BeatKind.Condition;
            return null;
        }

        private void Parse(Beat beat)
        {
            string raw = beat.Text;
            string line = raw.Trim();
            if (NonCommand(line) is BeatKind kind)
            {
                beat.Kind = kind;
                if (kind == BeatKind.Variable && !Regex.IsMatch(line, @"^\$[\w.]+\s*[-+*/]?=\s*\S+"))
                    Error(beat, "请检查变量、赋值符和操作数。");
                if (kind == BeatKind.Condition && !Regex.IsMatch(line, @"^if\s*\(.+\)$"))
                    Error(beat, "条件需要使用 if 和成对括号。");
                return;
            }

            var quotes = Quote.Matches(raw);
            if (quotes.Count >= 2 && !raw.Substring(0, quotes[0].Index).Contains("("))
            {
                beat.OpenQuote = quotes[0].Index;
                beat.CloseQuote = quotes[1].Index;
            }
            if (quotes.Count % 2 != 0) Error(beat, "引号不成对，请核对原文。");
            string commandText = beat.HasQuote ? raw.Substring(beat.CloseQuote + 1) : raw;
            string resource = WorkbenchCatalog.Key(Draft.SourcePath);
            var calls = Catalog.Commands.Project(resource, beat.Index + 1, raw);
            List<string> existing = null;
            IReadOnlyList<CommandProjection> previous = null;
            CommandProjection Prior(CommandProjection call)
            {
                if ((call.Issues & (CommandIssue.DuplicateFlag | CommandIssue.UnusedFlag)) == 0) return null;
                var row = beat.Row;
                if (!row.Changed) return call;
                if (row.sourceLine == 0 || NonCommand(row.original.Trim()) != null) return null;
                previous ??= Catalog.Commands.Project(resource, row.sourceLine, row.original);
                return previous.ElementAtOrDefault(call.Ordinal - 1);
            }
            bool Preserved(CommandProjection call)
            {
                var row = beat.Row;
                if (!row.Changed) return true;
                if (row.sourceLine == 0 || NonCommand(row.original.Trim()) != null) return false;
                // Consume one original occurrence from this physical source row.
                // A neighboring edit can move its column but cannot mint another.
                existing ??= Catalog.Commands.Project(resource, row.sourceLine, row.original)
                    .Where(Catalog.Commands.Unregistered).Select(c => c.Raw.TrimStart()).ToList();
                return existing.Remove(call.Raw.TrimStart());
            }
            foreach (var call in calls)
                beat.Cues.Add(Catalog.Commands.Describe(call, raw, Catalog, Draft.SourcePath,
                    message => Issues.Add(new Issue(beat.Index, message, beat.Row.Changed, call.Ordinal)),
                    message => Issues.Add(new Issue(beat.Index, message, false, call.Ordinal)), Preserved, Prior(call), beat.Row.sourceLine));

            // A broken or dynamic command tail must never enter TagManager in the editor.
            if (calls.Any(c => (c.Issues & (CommandIssue.Dynamic | CommandIssue.Malformed)) != 0))
            {
                beat.Kind = BeatKind.Raw;
                return;
            }
            beat.Parsed = DialogueParser.Parse(raw);
            if (beat.Parsed.hasDialogue)
            {
                beat.Kind = beat.Parsed.speakerData?.charName?.ToLowerInvariant() switch
                {
                    "choice" => BeatKind.Choice, "input" => BeatKind.Input, _ => BeatKind.Speech
                };
                if (beat.HasQuote && commandText.Trim().Length != 0 && !beat.Parsed.hasComands)
                    Error(beat, "结束引号后有未解析文字，仅可按原文检查。");
            }
            if (beat.Parsed.hasDialogue) return;
            foreach (var cue in beat.Cues)
            {
                beat.Kind = cue.Operation switch
                {
                    "wait" => BeatKind.Wait, "load" => BeatKind.Load,
                    "mainsecene" => BeatKind.End, _ => BeatKind.Command
                };
            }
        }

        // Validate the original envelope outside Parse. Blank, comment, command and
        // structural replacements must not bypass the speech and placeholder contract.
        private void CheckEnvelope(Beat beat)
        {
            string original = beat.Row.original.Trim();
            if (original.StartsWith("#") || original.StartsWith("//")) return;
            if (original.StartsWith("-"))
            {
                if (beat.Kind != BeatKind.Option || beat.Text.Trim().Length == 1 ||
                    !Tokens(original).SequenceEqual(Tokens(beat.Text)))
                    Error(beat, "选项必须保留有效正文及原有占位符。");
                return;
            }
            var quotes = Quote.Matches(original);
            if (quotes.Count < 2) return;
            string prefix = original.Substring(0, quotes[0].Index).Trim();
            if (prefix.Contains("(") || prefix.StartsWith("$")) return;
            BeatKind expected = prefix.ToLowerInvariant() switch
            {
                "choice" => BeatKind.Choice, "input" => BeatKind.Input, _ => BeatKind.Speech
            };
            if (beat.Kind != expected || !beat.HasQuote || Quote.Matches(beat.Text).Count != quotes.Count)
            {
                Error(beat, "不能直接删除、注释或改变对白、输入或选择行的类型。请还原后编辑正文。");
                return;
            }
            string before = original.Substring(quotes[0].Index + 1, quotes[1].Index - quotes[0].Index - 1);
            string after = beat.Text.Substring(beat.OpenQuote + 1, beat.CloseQuote - beat.OpenQuote - 1);
            if (string.IsNullOrWhiteSpace(after) || !Tokens(before).SequenceEqual(Tokens(after)))
                Error(beat, "正文不能为空，且必须保留占位符和分段标记的内容及顺序。");
        }

        internal static IEnumerable<string> Tokens(string text) =>
            Placeholder.Matches(text).Cast<Match>().Select(m => m.Value);
    }
}
