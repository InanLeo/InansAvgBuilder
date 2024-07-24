using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using CHARACTERS;
using DIALOGUE;

public class TestCharacter : MonoBehaviour
{
    // Start is called before the first frame update
    void Start()
    {
        //Character Eirc = CharacterManager.instance.CreateCharacter("E");
        //Character Inan = CharacterManager.instance.CreateCharacter("i");
        //Character notfound = CharacterManager.instance.CreateCharacter("maomao");
        //Character Eircq = CharacterManager.instance.CreateCharacter("E");

        StartCoroutine(Test());
    }

    // Update is called once per frame

    IEnumerator Test()
    {
        Character Eirc = CharacterManager.instance.CreateCharacter("Eric");
        Character Inan = CharacterManager.instance.CreateCharacter("Inan");
        Character Mimu = CharacterManager.instance.CreateCharacter("Mimu1");

        List<string> lines = new List<string>()
        {
            "this is a line",
            "this is a line2",
        };
        yield return Eirc.Say(lines);

        lines = new List<string>()
        {
            "this is a line",
            "this is a line2",
        };
        yield return Mimu.Say(lines);

        lines = new List<string>()
        {
            "this is a line",
            "this is a line2",
        };
        yield return Inan.Say(lines);

        Debug.Log("finished");
    }
    void Update()
    {
        
    }
}
