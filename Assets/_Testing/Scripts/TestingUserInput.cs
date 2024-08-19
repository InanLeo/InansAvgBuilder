using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using CHARACTERS;

public class TestingUserInput : MonoBehaviour
{
    public InputPanel inputPanel;
    // Start is called before the first frame update
    void Start()
    {
        StartCoroutine(Running());
    }

    // Update is called once per frame
    void Update()
    {
        
    }

    IEnumerator Running()
    {
        Character Raelin = CharacterManager.instance.CreateCharacter("Raelin");

        yield return Raelin.Show();
        yield return Raelin.Say("hi, what's ur name");

        inputPanel.Show("what is your name");

        while (inputPanel.isWaitingOnUserInput)
            yield return null;

        string characterName = inputPanel.lastInput;

        yield return Raelin.Say($"nice to meet you {characterName}");
    }
}
