using System.Collections;
using System;
using System.Collections.Generic;
using UnityEngine;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;

namespace DIALOGUE
{

    public class DL_DIALOGUE_DATA
    {
        public string rawData { get; private set; } = string.Empty;
        public List<DIALOGUE_SEGMENT> segments;

        private const string segmentIdentifierPattern = @"\{[cas](\s\d*\.?\d*)?\}|\{w[ca](\s\d*\.?\d*){0,2}\}|\{n\}";

        public bool hasDialogue => segments.Count > 0;

        public DL_DIALOGUE_DATA(string rawDialogue)
        {
            this.rawData = rawDialogue;
            segments = RipSegments(rawDialogue);
        }

        public List<DIALOGUE_SEGMENT> RipSegments(string rawDialogue)
        {
            List<DIALOGUE_SEGMENT> segments = new List<DIALOGUE_SEGMENT>();
            MatchCollection matches = Regex.Matches(rawDialogue, segmentIdentifierPattern);

            int lastIndex = 0;
            DIALOGUE_SEGMENT segment = new DIALOGUE_SEGMENT();
            segment.dialogues = (matches.Count == 0 ? rawDialogue : rawDialogue.Substring(0, matches[0].Index));
            segment.startSignal = DIALOGUE_SEGMENT.StartSignal.NONE;
            segment.signalDelay = 0;
            segment.speechSpeed = 1.0f; // 默认语速
            segments.Add(segment);

            if (matches.Count == 0)
            {
                return segments;
            }
            else
            {
                lastIndex = matches[0].Index;
            }

            for (int i = 0; i < matches.Count; i++)
            {
                Match match = matches[i];
                segment = new DIALOGUE_SEGMENT();

                // 解析标记内容
                string signalMatch = match.Value.Substring(1, match.Length - 2);
                string[] signalSplit = signalMatch.Split(' ');

                segment.startSignal = (DIALOGUE_SEGMENT.StartSignal)Enum.Parse(typeof(DIALOGUE_SEGMENT.StartSignal), signalSplit[0].ToUpper());

                // 默认值
                segment.signalDelay = 0;
                segment.speechSpeed = 1.0f;

                if (signalSplit.Length == 2)
                {
                    // 针对 S 标记，只解析语速
                    if (segment.startSignal == DIALOGUE_SEGMENT.StartSignal.S)
                    {
                        float.TryParse(signalSplit[1], out segment.speechSpeed);
                    }
                    // WA 或 WC 类型，解析 delay
                    else if (segment.startSignal == DIALOGUE_SEGMENT.StartSignal.WA || segment.startSignal == DIALOGUE_SEGMENT.StartSignal.WC)
                    {
                        float.TryParse(signalSplit[1], out segment.signalDelay);
                    }
                    else
                    {
                        // 其他类型，解析语速
                        float.TryParse(signalSplit[1], out segment.speechSpeed);
                    }
                }
                else if (signalSplit.Length == 3)
                {
                    // 有两个参数时，分别解析 delay 和 speech speed
                    float.TryParse(signalSplit[1], out segment.signalDelay);
                    float.TryParse(signalSplit[2], out segment.speechSpeed);
                }

                // 获取对话文本
                int nextIndex = i + 1 < matches.Count ? matches[i + 1].Index : rawDialogue.Length;
                segment.dialogues = rawDialogue.Substring(lastIndex + match.Length, nextIndex - (lastIndex + match.Length));
                lastIndex = nextIndex;

                segments.Add(segment);
            }
            return segments;
        }

        public struct DIALOGUE_SEGMENT
        {
            public string dialogues;
            public StartSignal startSignal;
            public float signalDelay;
            public float speechSpeed;

            public enum StartSignal { NONE, C, A, WA, WC,S,N}

            public bool appendText => (startSignal == StartSignal.A || startSignal == StartSignal.WA || startSignal == StartSignal.S);

        }
    }
}
