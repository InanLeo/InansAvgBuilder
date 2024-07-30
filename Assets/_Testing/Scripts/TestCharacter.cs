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
        Character_Sprite Raelin = CharacterManager.instance.CreateCharacter("Raelin") as Character_Sprite;


        /*
        yield return new WaitForSeconds(1);

        Sprite bodySprite = Raelin.GetSprite("Raelin_3");
        
        Sprite faceSprite = Raelin.GetSprite("Raelin_9");
        Debug.Log(faceSprite);

        Raelin.TransitionSpreite(faceSprite, 1);
        Raelin.TransitionSpreite(bodySprite, 0);
        

        yield return new WaitForSeconds(1);

        yield return Raelin.Flip();
        yield return Raelin.FaceLeft();
        yield return Raelin.FaceRight(immediate:true);

        yield return new WaitForSeconds(1);

        yield return Raelin.TransitionColor(Color.red);

        yield return new WaitForSeconds(1);

        yield return Raelin.Highlight();

        yield return Raelin.TransitionColor(Color.white);

        */
        yield return null;
        
    }
    void Update()
    {
        
    }
}
