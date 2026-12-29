using System.Collections;
using System.Collections.Generic;
using COMMANDS;
using Unity.VisualScripting;
using UnityEngine;
using DIALOGUE;
using System.Linq;

namespace CHARACTERS
{

    public class CharacterManager : MonoBehaviour
    {

        public static CharacterManager instance { get; private set; }

        public Character[] allCharacters => characters.Values.ToArray();

        private Dictionary<string, Character> characters = new Dictionary<string, Character>();

        private CharacterConfigSO config => DialogueSystem.instance.config.characterConfigurationAsset;

        private const string CHARACTER_CASTING_ID = " as ";
        private const string CHARACTER_NAME_ID = "<charaname>";

        public string characterRootPathFormat => $"Character Art/{CHARACTER_NAME_ID}";

        public string characterPrefabNameFormat => $"Character - [{CHARACTER_NAME_ID}]";

        public string characterPrefabPathFormat => $"{characterRootPathFormat}/Character - [{CHARACTER_NAME_ID}]";

        [SerializeField]private RectTransform _characterpanel = null;
        public RectTransform characterpanel => _characterpanel;  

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

        public CharacterConfigData GetCharacterConfig(string characterName,bool getOriginal = false)
        {
            if (!getOriginal)
            {
                Character character = GetCharacter(characterName);
                if (character != null)
                    return character.config;
            }
            
            return config.GetConfig(characterName);
        }

        public Character GetCharacter(string characterName, bool createIfDoesNotExist = false)
        {
            if (characters.ContainsKey(characterName.ToLower()))
                return characters[characterName.ToLower()];
            else if (createIfDoesNotExist)
                return CreateCharacter(characterName);

            return null;
        }

        public bool HasCharacter(string characterName) => characters.ContainsKey(characterName.ToLower());

        public Character CreateCharacter(string characterName, bool revealAfterCreation = false)
        {
            if (characters.ContainsKey(characterName.ToLower()))
            {
                Debug.LogWarning($"A character call '{characterName}' already exist. Did not create the character");
                return null;
            }

            CHARACTER_INFO info = GetCharacterInfo(characterName);

            Character character = CreateCharacterFromInfo(info);

            characters.Add(info.name.ToLower(), character);

            if (revealAfterCreation)
            {
                character.Show();
            }

            return character;
        }

        private CHARACTER_INFO GetCharacterInfo(string characterName)
        {
            CHARACTER_INFO result = new CHARACTER_INFO();

            string[] nameData = characterName.Split(CHARACTER_CASTING_ID, System.StringSplitOptions.RemoveEmptyEntries);
            result.name = nameData[0];
            result.castingName = nameData.Length > 1 ? nameData[1] : result.name;

            result.config = config.GetConfig(result.castingName);

            result.prefab = GetPrefabForCharacter(result.castingName);

            result.rootCharacterFolder = FormatCharacterPath(characterRootPathFormat, result.castingName);

            return result;
        }

        private GameObject GetPrefabForCharacter(string charaterName)
        {
            string prefabpath = FormatCharacterPath(characterPrefabPathFormat, charaterName);
            return Resources.Load<GameObject>(prefabpath);
        }

        public string FormatCharacterPath(string path, string characterName) => path.Replace(CHARACTER_NAME_ID, characterName);

        private Character CreateCharacterFromInfo(CHARACTER_INFO info)
        {
            CharacterConfigData config = info.config;

            if (config.characterType == Character.CharacterType.Text)
                return new Character_Text(info.name,config);

            if (config.characterType == Character.CharacterType.sprite || config.characterType == Character.CharacterType.spriteSheet)
                return new Character_Sprite(info.name, config, info.prefab, info.rootCharacterFolder);

            if (config.characterType == Character.CharacterType.Live2D)
                return new Character_Live2D(info.name,config, info.prefab, info.rootCharacterFolder);

            if (config.characterType == Character.CharacterType.Model3D)
                return new Character_Model3D(info.name,config, info.prefab, info.rootCharacterFolder);

            return null;
        }

        public void SortChracters()
        {
            List<Character> activeCharacters = characters.Values.Where(c => c.root.gameObject.activeInHierarchy && c.isVisable).ToList();
            List<Character> inactiveCharacters = characters.Values.Except(activeCharacters).ToList();

            activeCharacters.Sort((a, b) => a.priority.CompareTo(b.priority));
            activeCharacters.Concat(inactiveCharacters);

            SortCharacters(activeCharacters);
        }

        public void SortChracters(string[] characterNames)
        {
            List<Character> sortedCharacters = new List<Character>();

            sortedCharacters = characterNames
                .Select(name => GetCharacter(name))
                .Where(character => character != null)
                .ToList();

            List<Character> remainningCharacter = characters.Values
                .Except(sortedCharacters)
                .OrderBy(Character => Character.priority)
                .ToList();

            sortedCharacters.Reverse();

            int startingPriority = remainningCharacter.Count > 0 ? remainningCharacter.Max(c => c.priority) : 0;
            for(int i = 0; i< sortedCharacters.Count; i++)
            {
                Character character = sortedCharacters[i];
                character.SetPriority(startingPriority + i + 1, autoSortCharactersOnUI: false);
            }

            
            List<Character> allCharacter = remainningCharacter.Concat(sortedCharacters).ToList();
            SortCharacters(allCharacter);
        }

        private void SortCharacters(List<Character> characterSortingOrder)
        {
            int i = 0;

            foreach(Character character in characterSortingOrder)
            {
                character.root.SetSiblingIndex(i++);
            }
        }

        private class CHARACTER_INFO
        {
            public string name = "name";
            public string castingName = "";

            public string rootCharacterFolder = "";

            public CharacterConfigData config = null;

            public GameObject prefab = null;
        }

        internal void RetireCast()
        {
            StopAllCoroutines();
            CharacterHighlighter.Instance.RetireSpeech();
            foreach (var actor in characters.Values)
            {
                if (!actor.root) continue;
                DG.Tweening.DOTween.Kill(actor.root);
                var group = actor.root.GetComponent<CanvasGroup>();
                if (group) DG.Tweening.DOTween.Kill(group);
                actor.root.gameObject.SetActive(false);
                actor.root.SetParent(null, false);
                Destroy(actor.root.gameObject);
            }
            characters.Clear();
        }

        public void DestroyAllCharacters()
        {
            foreach (var character in characters.Values)
            {
                if (character != null)
                {
                    Destroy(character.root.gameObject);
                }
            }

            characters.Clear();
        }

        public void HideAllCharacters()
        {
            foreach (var character in characters.Values)
            {
                if (character != null && character.isVisable) // Check if character is visible
                {
                    character.Hide(); // Assuming Character has a Hide() method
                }
            }
        }
    }
}
