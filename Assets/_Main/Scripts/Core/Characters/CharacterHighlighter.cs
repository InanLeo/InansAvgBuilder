using CHARACTERS;
using System.Collections;
using System.Collections.Generic;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.InputSystem;
using static TMPro.SpriteAssetUtilities.TexturePacker_JsonArray;

public class CharacterHighlighter : MonoBehaviour
{
    public static CharacterHighlighter Instance;

    public List<Character> characters = new List<Character>();

    // 用于控制是否启用高亮功能
    [SerializeField]public bool isHighlightingEnabled = true;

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
        DehighlightAll();
        yield return new WaitForSeconds(0.1f); // Give a short delay for dehighlight to process

        Character speaker = characters.Find(c => c.name == speakerName);
        if (speaker != null)
        {
            yield return speaker.Highlight();
        }

        Character_Sprite character = CharacterManager.instance.GetCharacter(speakerName,false) as Character_Sprite;
      
   
        if (character != null && characters.Contains(character))
        {
           
            CharacterConfigData configData = character.config; 

            // 查找包含 '_m_' 的所有表情
            List<string> expressions = new List<string>();
            foreach (var key in configData.sprites.Keys)
            {
                if (key.ToLower().Contains("_m_"))
                {
                    expressions.Add(key);
                }
            }

            // 如果有表情
            if (expressions.Count > 0)
            {
                // 随机选择一个表情
                string randomExpression = expressions[Random.Range(0, expressions.Count)];
                Sprite expressionSprite = configData.sprites[randomExpression];

                Sprite emptySprite = character.GetSprite("empty");

                // 设置表情
                character.TransitionSpreite(expressionSprite, 03);

                // 等待1-2秒
                float waitTime = Random.Range(1f, 3f);
                yield return new WaitForSeconds(waitTime);

                // 取消表情
                character.TransitionSpreite(emptySprite, 03);
            }
        }
    }


    public void DehighlightAll()
    {
        foreach (Character character in characters)
        {
            character.UnHighlight();
        }
    }

    public string FormatCharacterPath(string format, string name)
    {
        return string.Format(format, name);
    }


}
