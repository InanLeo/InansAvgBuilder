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
        // This reviewed actor window has one historical Shot19. Load2 has no earlier speech.
        // Legacy history application and arbitrary paths are never accepted from a file.
        internal string HistoryPayload => Convert.ToBase64String(Encoding.UTF8.GetBytes(
            JsonConvert.SerializeObject(log, Formatting.None)));

        internal static ResumeCapture FromScratch(ResumeCandidate candidate, string payload)
        {
            if (candidate == null || string.IsNullOrEmpty(payload) || payload.Length > 65536)
                throw new InvalidDataException("invalid-history");
            string text;
            try { text = new UTF8Encoding(false, true).GetString(Convert.FromBase64String(payload)); }
            catch (FormatException) { throw new InvalidDataException("invalid-history"); }
            string[] entries;
            try
            {
                using var input = new JsonTextReader(new StringReader(text)) { MaxDepth = 2, DateParseHandling = DateParseHandling.None };
                var records = JArray.Load(input);
                if (records.Any(v => v.Type != JTokenType.String) || records.Count > 1)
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
            if (entries.Length != 1) throw new InvalidDataException("missing-history");
            var asset = Resources.Load<TextAsset>("Dialogue Files/Yuri event DEMO");
            var source = asset == null ? null : FileManager.ReadConversation(asset, "Dialogue Files/Yuri event DEMO");
            if (!ConversationManager.VerifiedYuri(source) || !site.SameEdition(source.Origin))
                throw new InvalidDataException("changed-edition");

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
