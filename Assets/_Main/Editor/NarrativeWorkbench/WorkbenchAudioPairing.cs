using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    internal sealed partial class WorkbenchSceneWindow
    {
        private void AudioPairTools(WorkbenchManuscript.Line row)
        {
            if (WorkbenchLocaleChapter.Scope(Doc.document) == null || Doc.document == WorkbenchBranchReview.Resource) return;
            if (row.sounds.Count > 0)
            {
                string unit = WorkbenchAudioPublication.Pair(Doc, row);
                GUILayout.Label(string.IsNullOrEmpty(unit) ? "发布前请核对英文锚点。" : "英文锚点 · " + unit, EditorStyles.helpBox);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("核对英文锚点")) Act(() => PickEnglish(row));
                    if (GUILayout.Button("更新全章库引用版本")) Act(() =>
                    {
                        if (!EditorUtility.DisplayDialog("更新工作稿声音引用", "使用当前已保存的库和素材版本。发布前仍需逐项核对双语差异。", "更新工作稿", "取消")) return;
                        draft.Change("更新音频库引用", WorkbenchAudioPublication.RefreshPins);
                        Rebuild();
                    });
                }
            }
            if (GUILayout.Button("核对正式声音基准")) Act(() =>
            {
                var doc = JsonUtility.FromJson<WorkbenchManuscript>(draft.Revision);
                WorkbenchAudioPublication.Adopt(doc);
                if (doc.audioParent == Doc.audioParent) { notice = "正式声音基准一致。"; return; }
                if (!EditorUtility.DisplayDialog("声音基准已改变", "保留本地事件，以最新正式声音为差异基准。再次发布将替换该章编排，请核对全部删改。", "采用最新基准", "取消")) return;
                draft.Change("更新正式声音基准", value => value.audioParent = doc.audioParent);
                Rebuild();
            });
        }

        private void PickEnglish(WorkbenchManuscript.Line row)
        {
            var path = WorkbenchWorkingCopy.PathFor(Doc);
            var paired = catalog.Alternate(path);
            var source = WorkbenchAudioPublication.Anchors(path, catalog).SingleOrDefault(a => a.line == row.original);
            Require(paired != null && source != null && row.origin == Origin(source.unit), "仅支持单片段、已映射且未移动的主线对白。");
            var menu = new GenericMenu();
            var revision = draft.Revision;
            var english = WorkbenchExchange.Hash(WorkbenchLocaleJournal.Read(paired));
            Require(english == Doc.audioEnglish, "英文来源未核对或版本已改变。");
            foreach (var a in WorkbenchAudioPublication.Anchors(paired, catalog).Where(a => a.speaker == row.actor))
            {
                string label = a.line + "  " + a.raw.Replace('/', '／');
                menu.AddItem(new GUIContent(label), a.unit == WorkbenchAudioPublication.Pair(Doc, row), () => Act(() =>
                {
                    Require(revision == draft.Revision && english == WorkbenchExchange.Hash(WorkbenchLocaleJournal.Read(paired)),
                        "来源已变化，请重新核对。");
                    if (!EditorUtility.DisplayDialog("确认声音触发位置", source.line + "  " + source.raw + "\n" + label +
                        "\n仅关联声音，保留两种语言各自的对白和已读身份。", "确认配对", "取消")) return;
                    draft.Change("确认英文声音锚点", v => v.lines.Single(l => l.id == row.id).pairedAudioUnit = a.unit);
                    Rebuild();
                }));
            }
            Require(menu.GetItemCount() > 0, "英文稿没有可确认的同角色锚点。");
            menu.ShowAsContext();
        }
    }
}
