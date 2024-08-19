using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System.Text.RegularExpressions;
using System.Linq;

namespace DIALOGUE
{

    public class DL_SPEAKER_DATA
    {
        public string rawData { get; private set; } = string.Empty;
        public string charName, castName;

        public string displayName => isCastingName ? castName : charName;

        public Vector2 castPosition;

        public List<(int layer, string expression)> castExpression { get; set; }

        public bool isCastingName => castName != string.Empty;
        public bool isCastingPosition = false;
        public bool isCastingExpression => castExpression.Count > 0;

        public bool makeCharacterEnter = false;

        private const string NAMECAST_ID = " as ";
        private const string POSITIONCAST_ID = " at ";
        private const string EXPRESSIONCAST_ID = " [";
        private const char AXISDELIMITER = ':';
        private const char EXPREESIONLAYER_JOINER = ',';
        private const char EXPRESSIONLAYER_DELIMITER = ':';
        private const string ENTER_KEYWORD = "enter ";

        private string ProcessKeywords(string rawSpeaker)
        {
            if (rawSpeaker.StartsWith(ENTER_KEYWORD))
            {
                rawSpeaker = rawSpeaker.Substring(ENTER_KEYWORD.Length);
                makeCharacterEnter = true;
            }

            return rawSpeaker;
        }

        public DL_SPEAKER_DATA(string rawSpeaker)
        {
            rawData = rawSpeaker;
            rawSpeaker = ProcessKeywords(rawSpeaker);

            string pattern = @$"{NAMECAST_ID}|{POSITIONCAST_ID}|{EXPRESSIONCAST_ID.Insert(EXPRESSIONCAST_ID.Length - 1, @"\")}";
            MatchCollection matches = Regex.Matches(rawSpeaker, pattern);

            castName = "";
            castPosition = Vector2.zero;
            castExpression = new List<(int layer, string expression)>();

            if (matches.Count == 0)
            {
                charName = rawSpeaker;
                castName = "";
                castPosition = Vector2.zero;
                castExpression = new List<(int layer, string expression)>();
                return;
            }

            int index = matches[0].Index;

            charName = rawSpeaker.Substring(0, index);

            for (int i = 0; i < matches.Count; i++)
            {
                Match match = matches[i];
                int startIndex = 0, endIndex = 0;

                if (match.Value == NAMECAST_ID)
                {

                    startIndex = match.Index + NAMECAST_ID.Length;
                    endIndex = (i < matches.Count - 1) ? matches[i + 1].Index : rawSpeaker.Length;
                    castName = rawSpeaker.Substring(startIndex, endIndex - startIndex);
                }
                else if (match.Value == POSITIONCAST_ID)
                {
                    isCastingPosition = true;
                    startIndex = match.Index + POSITIONCAST_ID.Length;
                    endIndex = (i < matches.Count - 1) ? matches[i + 1].Index : rawSpeaker.Length;
                    string castPos = rawSpeaker.Substring(startIndex, endIndex - startIndex);

                    string[] axis = castPos.Split(AXISDELIMITER, System.StringSplitOptions.RemoveEmptyEntries);

                    float.TryParse(axis[0], out castPosition.x);

                    if (axis.Length > 1)
                    {
                        float.TryParse(axis[1], out castPosition.y);
                    }
                }
                else if (match.Value == EXPRESSIONCAST_ID)
                {
                    startIndex = match.Index + EXPRESSIONCAST_ID.Length;
                    endIndex = (i < matches.Count - 1) ? matches[i + 1].Index : rawSpeaker.Length;

                    // 确保 endIndex - startIndex 不会超出字符串范围
                    if (endIndex > rawSpeaker.Length)
                    {
                        endIndex = rawSpeaker.Length;
                    }

                    // 这里要注意 Substring 的第二个参数是长度，所以需要 (endIndex - startIndex)
                    string castExp = rawSpeaker.Substring(startIndex, endIndex - startIndex -1);

                    castExpression = castExp.Split(EXPREESIONLAYER_JOINER)
                    .Select(x =>
                    {
                        var parts = x.Trim().Split(EXPRESSIONLAYER_DELIMITER);

                        if (parts.Length >= 2)
                        {
                            return (int.Parse(parts[0]), parts[1]);
                        }
                        else
                        {
                            return (0, parts[0]);
                        }
                        
                    }).ToList();
                }
            }
        }

    }
}