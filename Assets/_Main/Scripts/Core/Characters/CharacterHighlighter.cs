using CHARACTERS;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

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
        if (!isHighlightingEnabled) return; // 如果禁用高亮，则不进行任何操作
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
