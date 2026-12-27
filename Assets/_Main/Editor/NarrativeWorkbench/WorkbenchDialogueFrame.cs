using System;
using System.Collections.Generic;
using UnityEngine;

namespace Goldfish.Narrative.Editor
{
    // Top-left reference coordinates in the Director stage. Slots address the
    // original glyphs. Line breaks and punctuation never enter the source.
    internal sealed class WorkbenchDialogueFrame
    {
        internal const float Width = 1920, Height = 1080, Size = 38;
        internal readonly Vector2[] Centers;
        internal readonly bool Vertical;
        internal Rect Box;
        internal bool Overflow;
        internal readonly string Text;
        internal const string Opening = "（《【〈「『“‘〔";
        internal const string Closing = "）》】〉」』”’〕，。！？、；：…,.!?";
        internal static bool Rotate(char c) => (Opening + "）》】〉」』”’〕…—").IndexOf(c) >= 0;
        internal static bool Raised(char c) => "，。、".IndexOf(c) >= 0;
        internal static bool Unsafe(string text) => string.IsNullOrWhiteSpace(text) || text.Length > 2000 ||
            text.IndexOfAny(new[] { '$', '<', '>', '\r', '\n', '\t' }) >= 0 || Array.Exists(text.ToCharArray(), char.IsSurrogate);

        internal WorkbenchDialogueFrame(WorkbenchDialogueLayout layout, string text, bool english, Func<int, float> measure)
        {
            Text = text;
            Centers = new Vector2[text.Length];
            bool separate = english && layout.Separate;
            float x = separate ? layout.englishX : layout.x;
            float y = separate ? layout.englishY : layout.y;
            bool vertical = !english && layout.Vertical;
            float w = separate ? layout.width : layout.preset is 0 or 1 ? .68f : .36f;
            int cut = separate ? layout.breakAfter : 0;
            if (!Compose(vertical, w, x, y, cut, measure))
            {
                Overflow = true;
                vertical = false;
                // The real player retains the native bottom frame. In the
                // editor show the full overflow text in the inspector too.
                Compose(false, .82f, .5f, .87f, 0, measure);
            }
            Vertical = vertical;
        }

        private bool Compose(bool vertical, float width, float x, float y, int cut, Func<int, float> measure)
        {
            const float leading = 53, step = 45, inset = 24;
            float space = vertical ? 720 : width * Width - 2 * inset;
            var lines = new List<(int start, int end, float size)>();
            int start = 0, word = 0;
            float used = 0;
            for (int i = 0; i < Text.Length; i++)
            {
                char ch = Text[i];
                bool wordStart = ch != ' ' && (i == 0 || Text[i - 1] == ' ');
                if (wordStart) word++;
                float advance = vertical ? step : measure(i);
                float need = advance;
                if (wordStart && !vertical && ch < 128)
                {
                    for (int j = i + 1; j < Text.Length && Text[j] != ' ' && Text[j] < 128; j++) need += measure(j);
                    if (need > space) return false;
                }
                if (i + 1 < Text.Length && (Opening.Contains(ch) || Closing.Contains(Text[i + 1])))
                    need += vertical ? step : measure(i + 1);
                if (i > start && ((cut > 0 && wordStart && word == cut + 1) ||
                    (used + need > space && !Closing.Contains(ch) && ch != ' ')))
                {
                    lines.Add((start, i, used));
                    start = i;
                    used = 0;
                }
                Centers[i] = new Vector2(used + advance / 2, 0);
                used += advance;
                if (used > space + (ch == ' ' ? step : 0)) return false;
            }
            lines.Add((start, Text.Length, used));
            if (lines.Count > (vertical ? 4 : 6)) return false;
            float extent = 0;
            foreach (var line in lines) extent = Mathf.Max(extent, line.size);
            Vector2 size = vertical ? new Vector2(leading * lines.Count, extent) :
                new Vector2(space, leading * lines.Count);
            size += Vector2.one * (inset * 2);
            if (size.x > Width - 56 || size.y > Height - 116) return false;
            Box = new Rect(Mathf.Clamp(x * Width - size.x / 2, 28, Width - size.x - 28),
                Mathf.Clamp(y * Height - size.y / 2, 76, Height - size.y - 40), size.x, size.y);
            for (int k = 0; k < lines.Count; k++)
            {
                var line = lines[k];
                float cross = (k + .5f) * leading + inset;
                for (int j = line.start; j < line.end; j++)
                {
                    float along = Centers[j].x + inset;
                    Centers[j] = vertical ? new Vector2(Box.xMax - cross, Box.y + along) :
                        new Vector2(Box.x + along, Box.y + cross);
                }
            }
            return true;
        }

        internal Vector2 Offset(WorkbenchDialogueLayout layout, double elapsed)
        {
            if (Overflow || layout.entrance == 0) return Vector2.zero;
            float remaining = 1 - Mathf.Clamp01((float)elapsed / layout.seconds);
            float d = 36 * remaining * remaining;
            return layout.entrance switch
            {
                1 => Vector2.left * Mathf.Min(d, Box.x - 6),
                2 => Vector2.right * Mathf.Min(d, Width - 6 - Box.xMax),
                3 => Vector2.down * Mathf.Min(d, Box.y - 46),
                4 => Vector2.up * Mathf.Min(d, Height - 6 - Box.yMax),
                _ => Vector2.zero
            };
        }
    }
}
