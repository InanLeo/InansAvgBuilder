using System.Collections;
using System.Collections.Generic;
using COMMANDS;
using Unity.VisualScripting;
using UnityEngine;

namespace CHARACTERS
{

    public class CharacterManager : MonoBehaviour
    {
        public static CharacterManager instance { get; private set; }

        private Dictionary<string, Character> character = new Dictionary<string, Character>();

        private void Awake()
        {
            if (instance == null)
            {
                instance = this;

                
            }
            else
            {
                DestroyImmediate(gameObject);
            }
        }

        public Character CreateCharacter(string characterName)
        {
            if (character.ContainsKey(characterName.ToLower()))
            {
                Debug.LogWarning($"A character call '{characterName}' already exist. Did not create the character");
                return null;
            }

            return null;
        }
    }
}
