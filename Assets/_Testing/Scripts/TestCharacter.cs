using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using CHARACTERS;

public class TestCharacter : MonoBehaviour
{
    // Start is called before the first frame update
    void Start()
    {
        Character Eirc = CharacterManager.instance.CreateCharacter("E");
        Character Inan = CharacterManager.instance.CreateCharacter("i");
        Character notfound = CharacterManager.instance.CreateCharacter("maomao");
        Character Eircq = CharacterManager.instance.CreateCharacter("E");

        //
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
