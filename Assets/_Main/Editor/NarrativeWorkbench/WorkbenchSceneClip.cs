using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DIALOGUE;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchManuscript;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    // The packet contains data, never a runnable script. Both peers reconstruct
    // only these two kinds of line. There is no passthrough for command text.
    [Serializable]
    internal sealed class WorkbenchSceneClip
    {
        [Serializable]
        internal sealed class Shot
        {
            public string id, actor, body, name, purpose, maskGuid, maskStamp;
            public int number, width, height;
            public Slot[] slots;
            internal bool Speech => slots.Length == 0;
            internal string Token => "s" + id.Substring(5);
            internal string Source(WorkbenchCatalog catalog, string scope)
            {
                if (Speech)
                {
                    Require(body != null && !WorkbenchDialogueFrame.Unsafe(body) && !body.Contains('{') && !body.Contains('}'),
                        $"第 {number} 行含分段或特殊标记，场景试读只支持单段纯文本。");
                    return WorkbenchSceneImport.Speech(new Line { actor = actor, body = body, kind = "对白" }, catalog, false);
                }
                var s = slots.Single();
                string command = (s.blocking ? "[wait]" : "") + scope + ".show(" + Token + ")";
                var parsed = DialogueParser.Parse(command);
                var call = parsed.commandData.commands.Single();
                Require(!parsed.hasDialogue && call.name == scope + ".show" && call.arguments.Single() == Token &&
                    call.waitForCompletionm == s.blocking, "无法按原指令解析器绑定画面槽。");
                return command;
            }

            internal Texture2D Mask() => string.IsNullOrEmpty(maskGuid) ? null : WorkbenchSceneMedia.Image(maskGuid, maskStamp);
            internal Texture2D Resolve()
            {
                var slot = slots.Single();
                return !string.IsNullOrEmpty(slot.image) ? WorkbenchSceneMedia.Image(slot.image, slot.stamp) :
                    WorkbenchSceneMedia.Board(new Card { id = slot.plate, width = width, height = height, purpose = purpose }, 8192);
            }
        }

        internal const string Key = "Director/Scene";
        public string id, version;
        public int first, last, temporary;
        public Shot[] shots;

        internal static string Digest(string value) => WorkbenchExchange.Hash(new UTF8Encoding(false, true).GetBytes(value));
        internal string Summary => $"场景稿 · 中文选段 {first}–{last} · 临时旁白 {temporary} 句\n" +
            $"从空舞台开始 · {shots.Length} 项，含 {shots.Count(x => !x.Speech)} 个图片槽\n" +
            "仅演出本段标明的画面和单段对白。不载入上文、章节布局、历史或已读。\n" +
            string.Join("\n", shots.Take(5).Select(x => x.Speech ? $"第 {x.number} 行 · {x.actor} · " +
                x.body.Substring(0, Math.Min(38, x.body.Length)) : $"第 {x.number} 行 · {x.name} · " +
                WorkbenchSceneMedia.Describe(x.slots[0]))) + (shots.Length > 5 ? "\n其余请在场景稿核对。" : "");

        internal static WorkbenchSceneClip Select(WorkbenchSceneDraft draft, int first, int last, bool temporary)
        {
            var scene = draft.Value;
            Require(!draft.Dirty && draft.saved == draft.Revision && first >= 1 && last <= scene.lines.Count &&
                first <= last && last - first < 40, "请先保存场景稿，再选连续的 1–40 行。");
            return Build(scene, Digest(draft.Revision), first, last, temporary);
        }

        private static WorkbenchSceneClip Build(WorkbenchManuscript scene, string hash, int first, int last, bool temporary)
        {
            Require(first >= 1 && first <= last && last <= scene.lines.Count && last - first < 40, "保存稿与选段不一致。");
            var clip = new WorkbenchSceneClip { id = scene.id, version = hash, first = first, last = last };
            var selected = new List<Shot>();
            var catalog = new WorkbenchCatalog();
            for (int i = first; i <= last; i++)
            {
                var row = scene.lines[i - 1];
                if (row.kind is "空行" or "注释") continue;
                var shot = new Shot { id = row.id, number = i, slots = Array.Empty<Slot>() };
                if (row.Speech)
                {
                    WorkbenchSceneImport.Speech(row, catalog, temporary);
                    shot.body = row.body;
                    shot.actor = row.actor == "" ? "narrator" : row.actor;
                    if (row.actor == "") clip.temporary++;
                }
                else
                {
                    Require(row.kind == "画面" && row.slots.Length == 1, $"第 {i} 行为原文、标注或未支持的演出，请调整选段。");
                    var s = JsonUtility.FromJson<Slot>(JsonUtility.ToJson(row.slots[0]));
                    shot.slots = new[] { s };
                    if (s.plate != "")
                    {
                        var plate = scene.cards.Single(x => x.id == s.plate);
                        shot.name = plate.name; shot.purpose = plate.purpose;
                        shot.width = plate.width; shot.height = plate.height;
                    }
                    else
                    {
                        string path = catalog.AssetPath<Texture2D>(FilePaths.resources_backgroundImages, s.media);
                        Require(path != null, $"第 {i} 行为视频、缺图或未指定占位，请先绑定图片。");
                        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                        s.image = AssetDatabase.AssetPathToGUID(path);
                        s.stamp = WorkbenchSceneMedia.Stamp(texture);
                        shot.name = s.media;
                    }
                    if (!s.immediate && !string.IsNullOrEmpty(s.blend))
                    {
                        var mask = catalog.Resource<Texture2D>(FilePaths.resources_blendTextures + s.blend);
                        Require(mask && catalog.UniqueResource(mask), $"第 {i} 行的转场遮罩不可用。");
                        shot.maskGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(mask));
                        shot.maskStamp = WorkbenchSceneMedia.Stamp(mask);
                    }
                }
                selected.Add(shot);
            }
            clip.shots = selected.ToArray();
            return clip;
        }

        internal void CheckSaved(bool receiver)
        {
            Require(WorkbenchLocaleSet.Token(id, "scene."), "场景稿标识错误。");
            string root = WorkbenchExchange.SceneFolder(receiver);
            var bytes = WorkbenchLocaleJournal.Read(Path.Combine(root, id + ".json"), Bytes);
            Require(WorkbenchExchange.Hash(bytes) == version, "场景稿保存版本变化，请重新发送选段。");
            var doc = JsonUtility.FromJson<WorkbenchManuscript>(new UTF8Encoding(false, true).GetString(bytes));
            doc.Validate();
            Require(JsonUtility.ToJson(Build(doc, version, first, last, temporary > 0)) == JsonUtility.ToJson(this),
                "不能从保存稿及当前素材完整还原请求。");
        }

        internal string[] Verify(string request)
        {
            Require(Guid.TryParseExact(request, "N", out var nonce) && request == nonce.ToString("N") &&
                shots?.Length is > 0 and <= 40 && first >= 1 && last - first < 40 && last <= Limit &&
                temporary >= 0 && temporary <= shots.Length && shots.Last().Speech,
                "请选择以对白结束的短场景（最多 40 行）。");
            var catalog = new WorkbenchCatalog();
            int prior = first - 1;
            var ids = new HashSet<string>();
            long pixels = 0;
            var lines = new List<string>();
            foreach (var shot in shots)
            {
                Require(shot != null && shot.number > prior && shot.number <= last && WorkbenchLocaleSet.Token(shot.id, "line.") &&
                    ids.Add(shot.id) && shot.slots != null, "选段顺序或行身份不符。");
                prior = shot.number;
                if (!shot.Speech)
                {
                    var s = shot.slots.Single();
                    Require(Valid(s) && s.layer <= 8 && (s.immediate || s.speed >= .05f && s.speed <= 10) &&
                        (s.immediate || string.IsNullOrEmpty(s.blend) || shot.Mask()), $"第 {prior} 行画面参数或遮罩无效。");
                    if (!string.IsNullOrEmpty(s.image)) WorkbenchSceneMedia.Image(s.image, s.stamp);
                    else
                    {
                        Require(WorkbenchLocaleSet.Token(s.plate, "plate.") && shot.width is >= 16 and <= 8192 &&
                            shot.height is >= 16 and <= 8192 && (long)shot.width * shot.height <= 8388608,
                            $"第 {prior} 行占位尺寸或标识无效。");
                        pixels += (long)shot.width * shot.height;
                        Require(pixels <= 16777216, "选段占位超过显存预算，请缩短试演区间。");
                    }
                }
                lines.Add(shot.Source(catalog, "director" + request));
            }
            return lines.ToArray();
        }
    }

    internal static partial class WorkbenchExchange
    {
        internal static string SceneFolder(bool receiving)
        {
            string root = Root(receiving);
            string author = root.Substring(0, root.Length - Target.Length - 1);
            if (Directory.Exists(author + "/Logs/WorkbenchChecks/Source") &&
                Application.productName == "WorkbenchChecksB92C") author += "/Logs/WorkbenchChecks/Source";
            Plain(author + "/GoldfishDirector");
            Plain(author + "/GoldfishDirector/Scenes");
            return author + "/GoldfishDirector/Scenes";
        }

        private static string SceneProof()
        {
            var asset = Resources.Load<TextAsset>(WorkbenchGameRoute.Key);
            var original = WorkbenchDraft.Open(AssetDatabase.GetAssetPath(asset));
            try
            {
                var script = new WorkbenchScript(original, new WorkbenchCatalog());
                // Verify the real paired game's dependencies. No original line is
                // executed, no story address is assigned to the private clip.
                string issue = WorkbenchGameRoute.Plan(script, 2, false, out var plan);
                Require(issue == null, issue);
                issue = WorkbenchGameRoute.Validate(plan, out _);
                Require(issue == null, issue);
                return WorkbenchImportedEdition.PlaybackVersion(asset);
            }
            finally { UnityEngine.Object.DestroyImmediate(original); }
        }

        internal static Ticket SceneRequest(WorkbenchSceneDraft draft, int first, int last, bool temporary)
        {
            var clip = WorkbenchSceneClip.Select(draft, first, last, temporary);
            var id = Guid.NewGuid().ToString("N");
            string content = JsonUtility.ToJson(clip);
            string[] lines = clip.Verify(id);
            return new Ticket
            {
                id = id, issued = DateTime.UtcNow.Ticks, scene = content, source = WorkbenchSceneClip.Key,
                locale = WorkbenchGameRoute.Locale, sourceVersion = clip.version, manifest = WorkbenchGameRoute.Manifest,
                runtime = Revision(), readers = SceneProof(), candidate = WorkbenchSceneClip.Digest(content),
                dependencies = WorkbenchSceneClip.Digest(string.Join("\n", lines)), edits = Array.Empty<Edit>(),
                selected = first, handoff = clip.shots.First(x => x.Speech).number, part = 1
            };
        }

        internal static void SendScene(Ticket ticket, WorkbenchSceneDraft draft)
        {
            Require(!IsReceiver && !draft.Dirty && ticket.sourceVersion == WorkbenchSceneClip.Digest(draft.Revision) &&
                Tracked() == null, "请检查保存版本，先撤回或结束之前的试演请求。");
            VerifyScene(ticket, false);
            Publish(ticket);
        }

        internal static WorkbenchSceneClip VerifyScene(Ticket ticket, bool receiving)
        {
            Fresh(ticket);
            Require(ticket.Scene && !string.IsNullOrEmpty(ticket.scene) && ticket.locale == WorkbenchGameRoute.Locale &&
                ticket.source == WorkbenchSceneClip.Key && ticket.edits.Length == 0 && string.IsNullOrEmpty(ticket.layout) &&
                ticket.candidate == WorkbenchSceneClip.Digest(ticket.scene) && ticket.manifest == WorkbenchGameRoute.Manifest &&
                ticket.runtime == Revision(), "试演选段、语言、执行版本或映射不符。");
            var clip = JsonUtility.FromJson<WorkbenchSceneClip>(ticket.scene);
            clip.CheckSaved(receiving);
            string[] actual = clip.Verify(ticket.id);
            Require(clip.version == ticket.sourceVersion && clip.first == ticket.selected && ticket.part == 1 &&
                clip.shots.First(x => x.Speech).number == ticket.handoff && ticket.readers == SceneProof() &&
                WorkbenchSceneClip.Digest(string.Join("\n", actual)) == ticket.dependencies,
                "当前场景、解析结果或游戏来源已变化。");
            return clip;
        }

        internal static void SceneReached(WorkbenchGameRoute.Request request, int number)
        {
            var ticket = Active;
            Require(ticket.Scene && ticket.id == request.id && ticket.candidate == request.sourceVersion, "场景试演记录已过期。");
            var receipt = new Receipt { id = ticket.id, request = Fingerprint(ticket), version = ticket.candidate,
                runtime = ticket.runtime, activeKey = ticket.source, selected = ticket.selected, line = number, handed = true };
            SessionState.SetString(Evidence, JsonUtility.ToJson(receipt));
        }

        internal static void InvalidateScene()
        {
            if (string.IsNullOrEmpty(SessionState.GetString(Running, ""))) return;
            var ticket = Active;
            if (ticket.Scene) SessionState.SetString(Evidence, JsonUtility.ToJson(
                new Receipt { id = ticket.id, request = Fingerprint(ticket), invalid = true }));
        }

        internal static string SceneReport(Ticket ticket, WorkbenchSceneDraft draft)
        {
            Own(ticket);
            var clip = VerifyScene(ticket, false);
            Require(!draft.Dirty && WorkbenchSceneClip.Digest(draft.Revision) == clip.version, "当前稿不是这次试演的版本。");
            var result = Read<Receipt>(FileName(DirectoryName(false), ticket.id, "result"));
            Require(result.id == ticket.id && result.request == Fingerprint(ticket) && !result.invalid &&
                (!result.handed || result.activeKey == ticket.source && result.version == ticket.candidate &&
                 result.runtime == ticket.runtime && clip.shots.Any(x => x.Speech && x.number == result.line)),
                "场景稿回执、来源或隔离状态异常。");
            return result.handed ? $"选段已完整显示至第 {result.line} 行对白 · 不代表转场已完成。" : "提前结束，未观察到完整对白。";
        }
    }
}
