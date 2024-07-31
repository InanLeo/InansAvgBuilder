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
        Character_Sprite Guard = CreateCharacter("Guard as generic") as Character_Sprite;
        Character_Sprite RedGuard = CreateCharacter("RedGuard as generic") as Character_Sprite;
        Character_Sprite BlueGuard = CreateCharacter("BlueGuard as generic") as Character_Sprite;

        RedGuard.SetColor(Color.red);
        BlueGuard.SetColor(Color.blue);

        Raelin.SetPosition(new Vector2(0.3f, 0));
        RedGuard.SetPosition(new Vector2(0.45f, 0));
        BlueGuard.SetPosition(new Vector2(0.6f, 0));
        Guard.SetPosition(new Vector2(0.75f, 0));

        yield return new WaitForSeconds(1);

        Raelin.SetPriority(1);
        RedGuard.SetPriority(13);
        BlueGuard.SetPriority(14);
        Guard.SetPriority(15);


        yield return new WaitForSeconds(1);

        CharacterManager.instance.SortChracters(new string[] { "Raelin" });

        yield return new WaitForSeconds(1);

        CharacterManager.instance.SortChracters();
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
