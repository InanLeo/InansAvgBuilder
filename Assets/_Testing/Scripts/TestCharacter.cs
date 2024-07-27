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
        //Character Eirc = CharacterManager.instance.CreateCharacter("Female Student 2");
        //Character Inan = CharacterManager.instance.CreateCharacter("i");
        //Character notfound = CharacterManager.instance.CreateCharacter("maomao");
        //Character Eircq = CharacterManager.instance.CreateCharacter("E");

         StartCoroutine(Test());
    }

    // Update is called once per frame

    IEnumerator Test()
    {
        Character Raelin = CharacterManager.instance.CreateCharacter("Raelin");

        yield return new WaitForSeconds(1f);

        yield return Raelin.Hide();

        yield return new WaitForSeconds(0.5f);

        yield return Raelin.Show();

        yield return Raelin.Say("aaaaa");
    }
    void Update()
    {
        
    }
}
