using System;
using System.Linq;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Tables;
using Object = UnityEngine.Object;
using static Goldfish.Narrative.Editor.WorkbenchYuriExcerpt;

namespace Goldfish.Narrative.Editor
{
    // Standalone package tables, not registered with the game's Addressables.
    // Persist Unity's serialized StringTable fields. The sidecar carries shared
    // key IDs so no Unity instance ID or Excel number is ever an identity.
    internal sealed class WorkbenchLocaleTables : IDisposable
    {
        private readonly SharedTableData shared;
        private readonly StringTable zh, en;

        internal WorkbenchLocaleTables()
        {
            try
            {
                shared = ScriptableObject.CreateInstance<SharedTableData>();
                zh = ScriptableObject.CreateInstance<StringTable>();
                en = ScriptableObject.CreateInstance<StringTable>();
                zh.SharedData = en.SharedData = shared;
                zh.LocaleIdentifier = new LocaleIdentifier("zh-Hans");
                en.LocaleIdentifier = new LocaleIdentifier("en");
            }
            catch { Dispose(); throw; }
        }

        private void Bind(WorkbenchLocaleSet set, bool allocate)
        {
            shared.TableCollectionName = "GoldfishDirector." + set.Scope;
            // Attach all persistent IDs before asking Unity for new ones.
            foreach (var row in set.rows.OrderBy(r => r.tableId == SharedTableData.EmptyId))
            {
                Require(allocate || row.tableId != SharedTableData.EmptyId, "缺少表项编号，不能重新分配。");
                var entry = row.tableId == SharedTableData.EmptyId ? shared.AddKey(row.key) : shared.AddKey(row.key, row.tableId);
                Require(entry != null && entry.Key == row.key && entry.Id != SharedTableData.EmptyId &&
                    (row.tableId == SharedTableData.EmptyId || entry.Id == row.tableId), "本地化表项标识冲突。");
                row.tableId = entry.Id;
            }
        }

        private static string Serialize(StringTable table)
        {
            // The owner is reattached on load, not serialized as a transient scene reference.
            var owner = table.SharedData;
            table.SharedData = null;
            try
            {
                table.OnBeforeSerialize();
                return JsonUtility.ToJson(table);
            }
            finally { table.SharedData = owner; }
        }

        internal (string chinese, string english) Write(WorkbenchLocaleSet set, bool allocate)
        {
            set.Validate();
            Bind(set, allocate);
            foreach (var row in set.rows)
            {
                zh.AddEntry(row.tableId, row.Chinese);
                en.AddEntry(row.tableId, row.English);
            }
            return (Serialize(zh), Serialize(en));
        }

        private void Load(StringTable table, string data, string locale)
        {
            JsonUtility.FromJsonOverwrite(data, table);
            table.SharedData = shared;
            table.OnAfterDeserialize();
            Require(table.LocaleIdentifier.Code == locale && table.Count == shared.Entries.Count, "语言或表项数不符。");
        }

        internal void Read(WorkbenchLocaleSet set, string chinese, string english)
        {
            Require(set?.rows?.Length is > 0 and <= WorkbenchLocaleChapter.Limit && set.rows.All(r => r != null && !string.IsNullOrEmpty(r.key)) &&
                set.rows.Select(r => r.key).Distinct().Count() == set.rows.Length, "本地化伴随文件缺失或重复。");
            Bind(set, false);
            Load(zh, chinese, "zh-Hans");
            Load(en, english, "en");
            Require(StringTableCollection.GetRowEnumerator(zh, en).Count() == set.rows.Length, "双语表项无法一一对应。");
            foreach (var row in set.rows)
            {
                var source = zh.GetEntry(row.key);
                var translation = en.GetEntry(row.key);
                Require(source?.KeyId == row.tableId && translation?.KeyId == row.tableId &&
                    !source.IsSmart && !translation.IsSmart, "译文、正文和标识不一致，或含有未核对的格式。");
                row.Chinese = source.LocalizedValue;
                row.English = translation.LocalizedValue;
            }
            set.Validate();
        }

        public void Dispose()
        {
            if (zh) Object.DestroyImmediate(zh);
            if (en) Object.DestroyImmediate(en);
            if (shared) Object.DestroyImmediate(shared);
        }
    }
}
