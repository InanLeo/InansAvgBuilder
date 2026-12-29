    using CHARACTERS;
    using System.Collections;
    using System.Collections.Generic;
    using UnityEngine;
    using UnityEngine.InputSystem;

    public class CharacterHighlighter : MonoBehaviour
    {
        public static CharacterHighlighter Instance;

        public List<Character> characters = new List<Character>();

        // 用于控制是否启用高亮功能
        [SerializeField] public bool isHighlightingEnabled = true;

        private Character currentSpeaker = null;
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
        private object latestSpeech;
        private readonly Dictionary<Character, object> mouths = new();
#endif

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            else
            {
                Destroy(gameObject);
            }
        }

        private int pendingSpeech;
        internal bool SpeechSettled => pendingSpeech == 0;

        internal void RetireSpeech()
        {
            StopAllCoroutines();
            pendingSpeech = 0;
            characters.Clear();
            currentSpeaker = null;
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
            latestSpeech = null;
            mouths.Clear();
#endif
        }

        public void RegisterCharacter(Character character)
        {
            if (!characters.Contains(character))
            {
                characters.Add(character);
            }
        }

        public void UnregisterCharacter(Character character)
        {
            if (characters.Contains(character))
            {
                characters.Remove(character);
            }
        }

        public void DetectSpeakerAndHighlight(string speakerName)
        {
            StartCoroutine(TrackSpeech(speakerName));
        }

        private IEnumerator TrackSpeech(string speakerName)
        {
            pendingSpeech++;
            try { yield return HandleSpeakerHighlight(speakerName); }
            finally { pendingSpeech--; }
        }

        private IEnumerator HandleSpeakerHighlight(string speakerName)
        {
            Character speaker = characters.Find(c => c.name == speakerName);
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
            var route = VISUALNOVEL.VNManager.Session.Route;
            object ticket = route != null ? latestSpeech = new object() : null;
            bool Superseded() => route != null && (route != VISUALNOVEL.VNManager.Session.Route ||
                route.Current?.Terminal != false || latestSpeech != ticket || !characters.Contains(speaker));
#endif

            if (speaker != null && !isHighlightingEnabled)
            {
                yield return ContinueSpeakingAnimation(speaker);
            }
            else if (speaker != null && isHighlightingEnabled)
            {


                // 如果当前说话人和上一个说话人是同一个，则继续动画但不取消高亮
                if (speaker != null && speaker == currentSpeaker
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
                    && (route == null || speaker.highlighted)
#endif
                )
                {
                    yield return ContinueSpeakingAnimation(speaker);
                }
                else
                {
                    DehighlightAllExcept(speaker);
                    yield return new WaitForSeconds(0.1f); // 给取消高亮一个短暂的处理时间

                    if (speaker != null)
                    {
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
                        // Another line may have begun during the authored selection delay.
                        if (Superseded()) yield break;
#endif
                        currentSpeaker = speaker;
                        yield return speaker.Highlight();
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
                        if (route != null && Superseded()) yield break;
#endif
                        yield return ContinueSpeakingAnimation(speaker);
                    }
                }
            }
        }

        private IEnumerator ContinueSpeakingAnimation(Character speaker)
        {
            Character_Sprite character = CharacterManager.instance.GetCharacter(speaker.name, false) as Character_Sprite;

            if (character != null && characters.Contains(character))
            {
                CharacterConfigData configData = character.config;

                List<string> expressions = new List<string>();
                foreach (var key in configData.sprites.Keys)
                {
                    if (key.ToLower().Contains("_m_00"))
                    {
                        expressions.Add(key);
                    }
                }

                if (expressions.Count > 0)
                {
                    string randomExpression = expressions[Random.Range(0, expressions.Count)];
                    Sprite expressionSprite = configData.sprites[randomExpression];
                    Sprite emptySprite = character.GetSprite("empty");

#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
                    var route = VISUALNOVEL.VNManager.Session.Route;
                    object mouth = route != null ? mouths[speaker] = new object() : null;
#endif
                    character.TransitionSpreite(expressionSprite, 3);

                    float waitTime = Random.Range(1f, 2f);
                    yield return new WaitForSeconds(waitTime);

#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
                    if (route != null)
                    {
                        if (!mouths.TryGetValue(speaker, out var active) || active != mouth) yield break;
                        mouths.Remove(speaker);
                        if (VISUALNOVEL.VNManager.Session.Route != route || route.Current?.Terminal != false ||
                            !characters.Contains(speaker)) yield break;
                    }
#endif
                    character.TransitionSpreite(emptySprite, 3);
                }
            }
        }

        public void ToggleHighlight()
        {
            if (!isHighlightingEnabled)
            {
                isHighlightingEnabled = true;
            }
            else

            {
                isHighlightingEnabled = false;
            }

        }

        public void DehighlightAllExcept(Character exception)
        {
            foreach (Character character in characters)
            {
                if (character != exception)
                {
                    character.UnHighlight();
                }
            }
        }

        public string FormatCharacterPath(string format, string name)
        {
            return string.Format(format, name);
        }
    }
