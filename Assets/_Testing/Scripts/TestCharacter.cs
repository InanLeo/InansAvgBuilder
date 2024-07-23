using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using CHARACTERS;

public class TestCharacter : MonoBehaviour
{
    // Start is called before the first frame update
    void Start()
    {
        Character character = CharacterManager.instance.CreateCharacter("Inan");
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
