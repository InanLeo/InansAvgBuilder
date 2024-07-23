using System.Collections;
using System.Collections.Generic;
using COMMANDS;
using Unity.VisualScripting;
using UnityEngine;
using DIALOGUE;

namespace CHARACTERS
{

    public class CharacterManager : MonoBehaviour
    {

        public static CharacterManager instance { get; private set; }

        private Dictionary<string, Character> character = new Dictionary<string, Character>();

        private CharacterConfigSO config => DialogueSystem.instance.config.characterConfigurationAsset;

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

            CHARACTER_INFO info = GetCharacterInfo(characterName);

            return null;
        }

        private CHARACTER_INFO GetCharacterInfo(string characterName)
        {
            CHARACTER_INFO result = new CHARACTER_INFO();

            result.name = characterName;

            result.config = config.GetConfig(characterName);

            return result;
        }

        private class CHARACTER_INFO
        {
            public string name = "name";

            public CharacterConfigData config = null;
        }
    }
}
