using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CHARACTERS;
using COMMANDS;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Goldfish.Narrative.Editor
{
    // A single registered key replacement per physical line. No new dialogue
    // unit, resource index, controller, imported object or publication path.
    internal sealed class WorkbenchSpriteReview
    {
        internal readonly int Line, Ordinal, Layer, Column;
        internal readonly string Actor, From, To;
        private readonly string before, after;

        private WorkbenchSpriteReview(Beat prior, Beat next, Cue left, Cue right)
        {
            Line = prior.Index + 1;
            Ordinal = left.Call.Ordinal;
            Actor = left.Receiver;
            Layer = left.Get<int>("layer");
            Column = left.Value("sprite").Source.Column;
            From = left.Get<string>("sprite");
            To = right.Get<string>("sprite");
            before = prior.Text;
            after = next.Text;
        }

        private static void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidDataException(reason);
        }

        // Both projections come from the same current P4 catalog. Rebuild from
        // the old token and reparse so even an unrelated space cannot be lost.
        internal static WorkbenchSpriteReview Project(WorkbenchCommandAdapter commands, string path, Beat prior, Beat next)
        {
            int line = prior.Index + 1;
            string key = WorkbenchCatalog.Key(path);
            Require(prior.Index == next.Index && prior.Kind == BeatKind.Command && next.Kind == BeatKind.Command &&
                prior.Row.sourceLine == line && next.Row.sourceLine == line && prior.Text == next.Row.original &&
                prior.Arms.Count == 0 && next.Arms.Count == 0 && prior.Cues.Count > 0 && prior.Cues.Count == next.Cues.Count,
                "仅核验主线原有立绘行，不能改变来源、分支或指令数量。");
            var definition = commands.Find("setSprite", true);
            var layers = new HashSet<int>();
            WorkbenchSpriteReview edit = null;
            for (int i = 0; i < prior.Cues.Count; ++i)
            {
                var left = prior.Cues[i];
                var right = next.Cues[i];
                foreach (var cue in new[] { left, right })
                {
                    var call = cue.Call;
                    var sprite = cue.Value("sprite");
                    var layer = cue.Value("layer");
                    Require(cue.Supported && definition != null && call.Definition == definition &&
                        definition.Targets == TargetKind.Receiver && call.Resource == key && call.Line == line &&
                        call.Ordinal == i + 1 && !string.IsNullOrEmpty(cue.Receiver) && !call.Wait && !call.ExplicitWait &&
                        !call.UnusedFlags.Any() && cue.Get<bool>("immediate") && cue.Value("speed")?.Supplied == false &&
                        sprite?.Source != null && sprite.Supplied && !string.IsNullOrEmpty(cue.Get<string>("sprite")) &&
                        layer?.Source != null && layer.Flag != null && layer.Supplied && layer.Value is int n && n >= 0,
                        $"指令 {i + 1} · 需为有明确图层、立即执行的已注册立绘指令。");
                }
                Require(left.Receiver == prior.Cues[0].Receiver && right.Receiver == left.Receiver &&
                    left.Get<int>("layer") == right.Get<int>("layer") && layers.Add(left.Get<int>("layer")),
                    $"指令 {i + 1} · 同行须为同一角色的不同图层，禁止改变角色或图层。");
                if (left.Get<string>("sprite") == right.Get<string>("sprite")) continue;
                Require(edit == null, "每行只能核验一个立绘键，请还原额外改动。");
                edit = new WorkbenchSpriteReview(prior, next, left, right);
            }
            Require(edit != null, "未找到立绘键改动。");
            string rebuilt;
            try
            {
                rebuilt = WorkbenchCommandEdit.Write(commands, path, line, definition, edit.Actor, false,
                    new Dictionary<string, object> { ["sprite"] = edit.To }, prior.Cues[edit.Ordinal - 1]);
            }
            catch (InvalidOperationException e) { throw new InvalidDataException(e.Message, e); }
            Require(rebuilt == next.Text, $"指令 {edit.Ordinal} · 只允许替换立绘键，保留其他指令和参数原文。");
            return edit;
        }

        // A display name on a later speech is never a declaration. Require an
        // explicit direct creation in one local, unambiguous root prefix.
        internal int Declaration(IReadOnlyList<Beat> beats) => Declaration(beats, Line, Actor);

        internal static int Declaration(IReadOnlyList<Beat> beats, int line, string actor)
        {
            int found = 0;
            for (int i = 0; i < line - 1; ++i)
            {
                var beat = beats[i];
                Require(beat.Row.sourceLine == i + 1 && beat.Arms.Count == 0 &&
                    beat.Kind is not (BeatKind.Condition or BeatKind.Choice or BeatKind.Load or BeatKind.End),
                    $"第 {i + 1} 行 · 分支或跨章入口尚未核验，无法绑定角色。");
                var speaker = beat.Parsed?.speakerData;
                if (found == 0 && speaker != null && (speaker.makeCharacterEnter || speaker.isCastingExpression ||
                    speaker.isCastingPosition) && string.Equals(speaker.charName, actor, StringComparison.CurrentCultureIgnoreCase))
                    throw new InvalidDataException($"第 {i + 1} 行 · 角色在明确声明前已参与演出。");
                foreach (var cue in beat.Cues)
                {
                    Require(cue.Operation != "load", $"第 {i + 1} 行 · 切换剧本后的角色状态未知。");
                    if (cue.Operation != "createcharacter") continue;
                    string name = cue.Get<string>("actor");
                    Require(cue.Supported && !string.IsNullOrWhiteSpace(name), $"第 {i + 1} 行 · 角色声明无法确认。");
                    if (!name.Split(new[] { " as " }, StringSplitOptions.None)[0].Equals(actor,
                        StringComparison.CurrentCultureIgnoreCase)) continue;
                    Require(found == 0 && name == actor && !beat.Row.Changed && beat.Cues.Count == 1,
                        $"第 {i + 1} 行 · 角色声明重复、改名或发生变化，请核对原稿。");
                    found = i + 1;
                }
            }
            Require(found > 0, "未找到唯一的原稿角色声明 · " + actor);
            return found;
        }

        internal static void Unique(IEnumerable<CharacterConfigData> definitions, string name)
        {
            int count = definitions.Count(item => item != null &&
                (string.Equals(item.name, name, StringComparison.CurrentCultureIgnoreCase) ||
                 string.Equals(item.alias, name, StringComparison.CurrentCultureIgnoreCase)));
            Require(count == 1, $"角色“{name}”匹配 {count} 个定义。请核对名称和别名，不按排列顺序猜测。");
        }

        // Raw text remains editable. Only newly touched static calls need
        // this check. An unchanged neighbor keeps its original legacy status.
        internal static string ReferenceIssue(Cue cue, bool known, int count, Func<int, string, bool> resolves)
        {
            string name = cue.Get<string>("sprite");
            int layer = cue.Get<int>("layer");
            if (known && layer >= 0 && layer < count && !string.IsNullOrEmpty(name) && resolves(layer, name)) return null;
            string reason = !known ? "未确认角色或分支入口" : layer < 0 || layer >= count ?
                "预制体没有该图层" : "未找到对应立绘或渲染组件";
            return $"指令 {cue.Call.Ordinal} · 第 {cue.Value("sprite")?.Source?.Column ?? cue.Call.Column} 列 · " +
                $"{cue.Receiver} 图层 {layer} / {name} · {reason}。请核对原稿或重新选择。";
        }

        internal static void CheckReferences(WorkbenchScript script, Beat beat)
        {
            if (!beat.Cues.Any(c => c.Operation == "setsprite")) return;
            var commands = script.Catalog.Commands;
            var original = beat.Row.sourceLine > 0 ? commands.Project(WorkbenchCatalog.Key(script.Draft.SourcePath),
                beat.Row.sourceLine, beat.Row.original) : Array.Empty<CommandProjection>();
            foreach (var cue in beat.Cues)
            {
                if (cue.Operation != "setsprite" || !cue.Supported ||
                    original.Any(p => p.Ordinal == cue.Call.Ordinal && p.Raw == cue.Call.Raw)) continue;
                var frame = new WorkbenchStage(script, beat.Index, cue.Call.Ordinal);
                var actor = frame.Actors.FirstOrDefault(a => a.Name.Equals(cue.Receiver, StringComparison.OrdinalIgnoreCase));
                string issue = ReferenceIssue(cue, !frame.SkippedBranches && actor?.Config?.sprites != null && actor.Root,
                    actor?.Layers.Count ?? 0, (i, key) => actor.Layers[i].Image &&
                        actor.Config.sprites.TryGetValue(key, out var target) && target);
                if (issue != null) script.Issues.Add(new WorkbenchScript.Issue(beat.Index, issue, true, cue.Call.Ordinal));
            }
        }

        // A typed selection cannot silently follow a changed resource at scratch
        // export either. Opaque raw scratch edits have no such evidence.
        internal static void VerifyTracked(WorkbenchScript script)
        {
            var edited = script.Beats.Where(b => b.Row.Changed && !string.IsNullOrEmpty(b.Row.spriteProof)).ToArray();
            if (edited.Length == 0) return;
            var baseline = WorkbenchDraft.Open(script.Draft.SourcePath);
            try
            {
                var original = new WorkbenchScript(baseline, script.Catalog);
                foreach (var beat in edited)
                {
                    Require(beat.Row.sourceLine == beat.Index + 1 && beat.Index < original.Beats.Count,
                        "立绘所在行的来源已移动，请重新核对。");
                    Inspect(original, script, beat.Index);
                }
            }
            finally { Object.DestroyImmediate(baseline); }
        }

        internal static string Id(Object item)
        {
            if (!item || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(item, out string guid, out long local) ||
                string.IsNullOrEmpty(guid) || local == 0)
                throw new InvalidDataException("请选用已有项目资源，无法确认资源标识。");
            return guid + "/" + local.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        internal static string Pick(IEnumerable<KeyValuePair<string, string>> keys, string id)
        {
            var matches = keys.Where(k => k.Value == id).Select(k => k.Key).Take(2).ToList();
            Require(matches.Count == 1 && !string.IsNullOrWhiteSpace(matches[0]),
                "该立绘不属于当前角色或对应多个键。请按原稿核对资源键。");
            return matches[0];
        }

        internal WorkbenchDifference.Change Describe(string key, string locale, string source, int creation,
            string oldId, string newId, string evidence, string expected)
        {
            Require(!string.IsNullOrEmpty(oldId) && !string.IsNullOrEmpty(newId) && oldId != newId &&
                !string.IsNullOrEmpty(evidence) && creation > 0 && creation < Line,
                "立绘未解析、资源相同或缺少角色来源。");
            string proof = WorkbenchExchange.Hash(System.Text.Encoding.UTF8.GetBytes(string.Join("\n",
                key, locale, source, Line, Ordinal, Actor, creation, Layer, before, after, oldId, newId, evidence)));
            if (expected != null)
                Require(expected == proof, "角色、资源或原稿依据已变化，或缺少立绘选择记录。请还原该行后通过指令属性重新选择。");
            string label = $"指令 {Ordinal} · {Actor}（原第 {creation} 行创建） · 图层 {Layer} · 立绘键（原第 {Column} 列）\n" +
                $"{From} → {To}\n原资源 {oldId}\n新资源 {newId}";
            return new WorkbenchDifference.Change(Line, null, null, label, before, after, proof);
        }

        internal static WorkbenchDifference.Change Inspect(WorkbenchScript original, WorkbenchScript current, int index,
            int selectedOrdinal = 0, Sprite picked = null)
        {
            var draft = current.Draft;
            var prior = original.Beats[index];
            var next = current.Beats[index];
            var edit = Project(current.Catalog.Commands, draft.SourcePath, prior, next);
            int declaration = edit.Declaration(current.Beats);
            var frame = new WorkbenchStage(current, index, 0);
            var actor = frame.Actors.FirstOrDefault(a => a.Name == edit.Actor);
            Require(!frame.SkippedBranches && actor?.Config?.sprites != null && actor.Root &&
                actor.Config.characterType == Character.CharacterType.sprite &&
                edit.Layer < actor.Layers.Count && actor.Layers[edit.Layer].Image, "角色、预制体或图层无法核验。");
            Require(current.Catalog.UniqueResource(actor.Root.gameObject), "角色预制体的资源路径重复或无法确认。");
            var sprites = actor.Config.sprites;
            Sprite Resolve(string key) => sprites.TryGetValue(key, out var sprite) && sprite ? sprite :
                throw new InvalidDataException($"角色 {edit.Actor} 缺少立绘资源 · {key}");
            var oldSprite = Resolve(edit.From);
            var newSprite = Resolve(edit.To);
            if (selectedOrdinal != 0)
                Require(selectedOrdinal == edit.Ordinal && picked && picked == newSprite,
                    "选择的指令或立绘已变化，请刷新资源后重新选择。");
            string evidence = WorkbenchRouteEvidence.SpriteBinding(actor,
                prior.Cues.Select(c => Resolve(c.Get<string>("sprite"))).Append(newSprite));
            return edit.Describe(WorkbenchCatalog.Key(draft.SourcePath), WorkbenchCatalog.Locale(draft.SourcePath),
                current.Version, declaration, Id(oldSprite), Id(newSprite), evidence,
                selectedOrdinal == 0 ? next.Row.spriteProof ?? "" : null);
        }

        // Capture at explicit typed commit, outside repaint. The hash lives on
        // the same Undo target as the key. A raw change cannot inherit it.
        internal static string Capture(WorkbenchScript script, int index, int ordinal, string text, Sprite picked)
        {
            var draft = script.Draft;
            Require(draft.Current && script.Revision == draft.Revision && draft.Rows[index].sourceLine == index + 1 &&
                !EditorApplication.isCompiling && !EditorApplication.isUpdating, "原稿、选择或导入状态已变化，请重新核验。");
            var baseline = WorkbenchDraft.Open(draft.SourcePath);
            WorkbenchDraft copy = null;
            try
            {
                copy = draft.Candidate(index, text, false);
                var catalog = new WorkbenchCatalog();
                var prior = new WorkbenchScript(baseline, catalog);
                var current = new WorkbenchScript(copy, catalog);
                Require(prior.Version == script.Version && draft.Matches(WorkbenchPair.Imported(
                    WorkbenchCatalog.Key(draft.SourcePath)).bytes), "导入版本与原稿不符。");
                WorkbenchReview.CheckStage(prior, prior.Beats[index]);
                WorkbenchReview.CheckStage(current, current.Beats[index]);
                return Inspect(prior, current, index, ordinal, picked).SpriteProof;
            }
            finally
            {
                if (copy) Object.DestroyImmediate(copy);
                Object.DestroyImmediate(baseline);
            }
        }
    }
}