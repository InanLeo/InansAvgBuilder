using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using CHARACTERS;
using DIALOGUE;

public class TestCharacter : MonoBehaviour
{
    private Character CreateCharacter(string name) => CharacterManager.instance.CreateCharacter(name);
    // Start is called before the first frame update
    void Start()
    {
        //Character Eirc = CharacterManager.instance.CreateCharacter("Female Student 2");
        //Character Inan = CharacterManager.instance.CreateCharacter("i");
        //Character notfound = CharacterManager.instance.CreateCharacter("maomao");
        //Character Eircq = CharacterManager.instance.CreateCharacter("E");

         StartCoroutine(Test());
    }

    // Update is called once per frame

    IEnumerator Test()
    {
        Character Raelin = CharacterManager.instance.CreateCharacter("Generic");

        Character guard1 = CreateCharacter("Guard1 as Generic");
        Character guard2 = CreateCharacter("Guard2 as Generic");
        Character guard3 = CreateCharacter("Guard3 as Generic");

        yield return null;
    }
    void Update()
    {
        
    }
}
