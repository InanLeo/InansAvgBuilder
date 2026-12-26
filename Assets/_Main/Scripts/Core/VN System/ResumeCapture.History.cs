#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using DIALOGUE;
using History;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace VISUALNOVEL
{
    internal sealed partial class ResumeCapture
    {
        // The scratch container binds the entire view log to the memory envelope atomically.
        // Opening and excerpt have Shot19. The complete Honda route has a separate full window.
        // Legacy history application and arbitrary paths are never accepted from a file.
        internal string HistoryPayload => Convert.ToBase64String(Encoding.UTF8.GetBytes(
            JsonConvert.SerializeObject(log, Formatting.None)));

        internal static ResumeCapture FromScratch(ResumeCandidate candidate, string payload)
        {
            bool memory = candidate?.Boundary.Next?.Id == candidate?.Boundary.Current.Locale + OpeningResume.Face;
            if (candidate == null || string.IsNullOrEmpty(payload) || payload.Length > (memory ? 1024 * 1024 : 65536))
                throw new InvalidDataException("invalid-history");
            string text;
            try { text = new UTF8Encoding(false, true).GetString(Convert.FromBase64String(payload)); }
            catch (FormatException) { throw new InvalidDataException("invalid-history"); }
            string[] entries;
            try
            {
                using var input = new JsonTextReader(new StringReader(text)) { MaxDepth = 2, DateParseHandling = DateParseHandling.None };
                var records = JArray.Load(input);
                if (records.Any(v => v.Type != JTokenType.String) || records.Count > (memory ? 100 : 1))
                    throw new InvalidDataException("invalid-history");
                entries = records.Select(v => (string)v).ToArray();
            }
            catch (JsonException) { throw new InvalidDataException("invalid-history"); }
            var result = new ResumeCapture(ResumeMemory.Encode(candidate), entries);
            if (result.HistoryPayload != payload) throw new InvalidDataException("noncanonical-history");

            var site = candidate.Boundary.Current;
            if (site.Resource == StoryRunner.FlowerKey)
            {
                if (entries.Length != 0) throw new InvalidDataException("unexpected-history");
                return result;
            }

            var asset = Resources.Load<TextAsset>("Dialogue Files/Yuri event DEMO");
            var source = asset == null ? null : FileManager.ReadConversation(asset, "Dialogue Files/Yuri event DEMO");
            if (!ConversationManager.VerifiedYuri(source) || !site.SameEdition(source.Origin))
                throw new InvalidDataException("changed-edition");

            if (memory)
            {
                ValidateMemoryHistory(entries, site.Locale);
                return result;
            }
            if (entries.Length != 1) throw new InvalidDataException("missing-history");
            var line = DialogueParser.Parse(source.GetLines()[2]);
            var state = JsonUtility.FromJson<HistoryState>(entries[0]);
            var dialogue = state?.dialogue;
            if (dialogue == null || JsonUtility.ToJson(state) != entries[0] ||
                dialogue.currentDialogue != line.dialoguesData.segments.Single().dialogues ||
                dialogue.currentSpeaker != line.speakerData.displayName ||
                !Font(dialogue.speakerFont, dialogue.speakerFontSize) || !Font(dialogue.dialogueFont, dialogue.dialogueFontSize) ||
                state.characters?.Count != 0 || state.audio?.Count != 0 ||
                state.graphics?.Count != 1 || state.graphics[0]?.panelName != "Cinematic" ||
                state.graphics[0].layers?.Count != 1)
                throw new InvalidDataException("invalid-history");
            var layer = state.graphics[0].layers[0];
            if (layer == null || layer.depth != 0 || layer.isVideo || layer.useAudio ||
                layer.graphicName != "Shot19" || layer.graphicPath != FilePaths.resources_backgroundImages + "Shot19" ||
                Resources.Load<Texture>(layer.graphicPath) == null)
                throw new InvalidDataException("invalid-history-image");
            return result;
        }

        // Pin the ordered, independently observed 100-record window. Highlight and sprite
        // transitions vary with reveal timing. Validate them separately on a temporary copy
        // and retain every byte of the original log for review and subsequent evictions.
        private static void ValidateMemoryHistory(string[] entries, string locale)
        {
            if (entries.Length != 100) throw new InvalidDataException("missing-memory-history");
            var stable = new string[entries.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                var raw = entries[i];
                if (raw.Length > 16384) throw new InvalidDataException("oversized-entry");
                var state = JsonUtility.FromJson<HistoryState>(raw);
                if (state?.characters == null || JsonUtility.ToJson(state) != raw)
                    throw new InvalidDataException("invalid-entry");
                foreach (var actor in state.characters)
                {
                    if (actor == null || string.IsNullOrEmpty(actor.dataJSON))
                        throw new InvalidDataException("missing-sprite");
                    var data = JsonUtility.FromJson<CharacterData.SpriteData>(actor.dataJSON);
                    if (data?.layers?.Count != 4 || JsonUtility.ToJson(data) != actor.dataJSON)
                        throw new InvalidDataException("invalid-sprite");
                    for (int j = 0; j < data.layers.Count; j++)
                    {
                        var layer = data.layers[j];
                        if (layer == null || !KnownSprite(actor.characterName, j, layer.SpriteName))
                            throw new InvalidDataException("unknown-sprite");
                        for (int k = 0; k < 4; k++)
                            if (!(layer.color[k] >= 0 && layer.color[k] <= 1))
                                throw new InvalidDataException("invalid-color");
                    }
                    actor.dataJSON = "";
                    actor.isHighlighted = false;
                }
                stable[i] = JsonUtility.ToJson(state);
            }
            using var hash = System.Security.Cryptography.SHA256.Create();
            var bytes = hash.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", stable)));
            var expected = locale == "en" ? "EA1376341C230753A389E415A39BCD0B7337B6EBA0BAFB74FD66B6E7CE1D0597" :
                "648F8B446A11FEABE5949ECC7F917F7282677F13BC863ACB112F414335B7B5D2";
            if (BitConverter.ToString(bytes).Replace("-", "") != expected)
                throw new InvalidDataException("unreviewed-memory-history");
        }

        private static bool KnownSprite(string actor, int index, string sprite) => (actor, index) switch
        {
            ("Yuri", 0) => sprite == "yuri_body_00" || sprite == "yuri_body_01",
            ("Yuri", 1) => sprite == "empty" || sprite == "yuri_body_01",
            ("Yuri", 2) => sprite?.Length == 12 && sprite.StartsWith("yuri_face_0", StringComparison.Ordinal) &&
                sprite[11] >= '0' && sprite[11] <= '8',
            ("Yuri", 3) => sprite == "empty" || sprite == "yuri_face_00" || sprite == "yuri_M_00",
            ("Asako", 0) => sprite == "asako_body",
            ("Asako", 1) => sprite == "empty",
            ("Asako", 2) => sprite == "asako_face_01" || sprite == "asako_face_02" ||
                sprite == "asako_face_04" || sprite == "asako_face_05" || sprite == "asako_face_06",
            ("Asako", 3) => sprite == "empty" || sprite == "asako_M_00",
            _ => false
        };

        private static bool Font(string key, float size)
        {
            string prefix = FilePaths.resources_Font;
            return size > 0 && size <= 1024 && key != null && key.StartsWith(prefix, StringComparison.Ordinal) &&
                key.Length > prefix.Length && !key.Contains("..") && key.IndexOf('/', prefix.Length) < 0 &&
                !key.Contains("\\") && Resources.Load<TMPro.TMP_FontAsset>(key) != null;
        }
    }
}
#endif
