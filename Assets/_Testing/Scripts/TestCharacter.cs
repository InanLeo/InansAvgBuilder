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
        

        
         Character_Sprite guard2 = CreateCharacter("Guard2 as Generic") as Character_Sprite;
        //Character guard3 = CreateCharacter("Guard3 as Generic");



        //yield return new WaitForSeconds(1);
        guard2.SetPosition(Vector2.zero);
        Sprite gb = guard2.GetSprite("Somebody-Monk");
        yield return new WaitForSeconds(1);

        guard2.TransitionSpreite(gb);
        

        Character_Sprite Raelin = CreateCharacter("Raelin") as Character_Sprite;

        Sprite Rb = Raelin.GetSprite("Character-Realin_3");
        Sprite Rf = Raelin.GetSprite("Character-Realin_6");

        Raelin.SetSprite(Rb, 0);
        Raelin.SetSprite(Rf, 1);
        

        yield return null;
    }
    void Update()
    {
        
    }
}
