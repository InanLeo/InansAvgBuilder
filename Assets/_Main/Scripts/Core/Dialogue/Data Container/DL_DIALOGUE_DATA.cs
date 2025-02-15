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

        private const string segmentIdentifierPattern = @"\{[ca](\s\d*\.?\d*)?\}|\{w[ca](\s\d*\.?\d*){0,2}\}";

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

                // 解析延迟和语速
                segment.signalDelay = 0;
                segment.speechSpeed = 1.0f; // 默认语速

                if (signalSplit.Length == 2)
                {
                    // 如果只有一个参数，判断是不是 WA/WC 类型
                    if (segment.startSignal == DIALOGUE_SEGMENT.StartSignal.WA || segment.startSignal == DIALOGUE_SEGMENT.StartSignal.WC)
                    {
                        float.TryParse(signalSplit[1], out segment.signalDelay);
                    }
                    else
                    {
                        float.TryParse(signalSplit[1], out segment.speechSpeed);
                    }
                }
                else if (signalSplit.Length == 3)
                {
                    // 如果有两个参数，分别解析 delay 和 speech speed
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

            public enum StartSignal { NONE, C, A, WA, WC }

            public bool appendText => (startSignal == StartSignal.A || startSignal == StartSignal.WA);

        }
    }
}
