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
            StartCoroutine(HandleSpeakerHighlight(speakerName));
        }

        private IEnumerator HandleSpeakerHighlight(string speakerName)
        {
            Character speaker = characters.Find(c => c.name == speakerName);

            if (speaker != null && !isHighlightingEnabled)
            {
                yield return ContinueSpeakingAnimation(speaker);
            }
            else if (speaker != null && isHighlightingEnabled)
            {


                // 如果当前说话人和上一个说话人是同一个，则继续动画但不取消高亮
                if (speaker != null && speaker == currentSpeaker)
                {
                    yield return ContinueSpeakingAnimation(speaker);
                }
                else
                {
                    DehighlightAllExcept(speaker);
                    yield return new WaitForSeconds(0.1f); // 给取消高亮一个短暂的处理时间

                    if (speaker != null)
                    {
                        currentSpeaker = speaker;
                        yield return speaker.Highlight();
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

                    character.TransitionSpreite(expressionSprite, 3);

                    float waitTime = Random.Range(1f, 2f);
                    yield return new WaitForSeconds(waitTime);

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
