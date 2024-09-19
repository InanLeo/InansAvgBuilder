using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using CHARACTERS;
using OpenCover.Framework.Model;

namespace History
{

    [System.Serializable]
    public class CharacterData
    {
        public string characterName;
        public string displayName;
        public bool enabled;
        public Color color;
        public int priority;
        public bool isHighlighted;
        public bool isFaceingLeft;
        public Vector2 position;
        public CharacterConfigCache characterConfig;

        public string dataJSON;

        [System.Serializable]

        public class CharacterConfigCache
        {
            public string name;
            public string alias;

            public Character.CharacterType characterType;

            public Color nameColor;
            public Color dialogueColor;

            public string nameFont;
            public string dialogueFont;

            public float NameFontSize = 32f;
            public float dialogueFontSize = 30f;

            public CharacterConfigCache(CharacterConfigData reference)
            {
                name = reference.name;
                alias = reference.alias;
                characterType = reference.characterType;

                nameColor = reference.nameColor;
                dialogueColor = reference.dialogueColor;

                nameFont = FilePaths.resources_Font + reference.nameFont.name;
                dialogueFont = FilePaths.resources_Font + reference.dialogueFont.name;

                NameFontSize = reference.nameFontSize;
                dialogueFontSize = reference.dialogueFontSize;

            }

           
        }

        public static List<CharacterData> Capture()
        {
            List<CharacterData> characters = new List<CharacterData>();

            foreach (var character in CharacterManager.instance.allCharacters)
            {
                if (!character.isVisable)
                    continue;

                CharacterData entry = new CharacterData();
                entry.characterName = character.name;
                entry.displayName = character.displayName;

                entry.enabled = character.isVisable;
                entry.color = character.color;
                entry.priority = character.priority;
                entry.isFaceingLeft = character.isFacingLeft;
                entry.isHighlighted = character.highlighted;
                entry.position = character.targetPosition;
                Debug.Log($"Capturing Position: {character.targetPosition}");
                entry.characterConfig = new CharacterConfigCache(character.config);

                switch (character.config.characterType)
                {
                    case Character.CharacterType.sprite:
                    case Character.CharacterType.spriteSheet:
                        SpriteData spriteData = new SpriteData();
                        spriteData.layers = new List<SpriteData.LayerData>();

                        Character_Sprite sc = character as Character_Sprite;
                        foreach (var layer in sc.layers)
                        {
                            var layerData = new SpriteData.LayerData();
                            layerData.color = layer.renderer.color;
                            layerData.SpriteName = layer.renderer.sprite.name;

                            spriteData.layers.Add(layerData);
                        }

                        entry.dataJSON = JsonUtility.ToJson(spriteData);
                        break;
                    case Character.CharacterType.Live2D:
                        break;
                    case Character.CharacterType.Model3D:
                        break;
                }
                characters.Add(entry);
            }

            return characters;
        }

        public static void Apply(List<CharacterData> data)
        {
            List<string> cache = new List<string>();

            foreach (CharacterData characterData in data)
            {
                Character character =
                    CharacterManager.instance.GetCharacter(characterData.characterName, createIfDoesNotExist: true);
                character.displayName = characterData.characterName;
                character.SetColor(characterData.color);

                if (characterData.isHighlighted)
                {
                    character.Highlight(immediate: true);
                }
                else
                {
                    character.UnHighlight(immediate: true);
                }

                character.SetPriority(characterData.priority);

                if (characterData.isFaceingLeft)
                {
                    character.FaceLeft(immediate: true);
                }
                else
                {
                    character.FaceRight(immediate: true);
                }

                character.SetPosition(characterData.position);
                character.isVisable = characterData.enabled;

                switch (character.config.characterType)
                {
                    case Character.CharacterType.sprite:
                    case Character.CharacterType.spriteSheet:
                        SpriteData sData = JsonUtility.FromJson<SpriteData>(characterData.dataJSON);
                        Character_Sprite sc = character as Character_Sprite;

                        for (int i = 0; i < sData.layers.Count; i++)
                        {
                            var layer = sData.layers[i];
                            if (sc.layers[i].renderer.sprite == null ||
                                sc.layers[i].renderer.sprite.name != layer.SpriteName)
                            {
                                Sprite sprite = sc.GetSprite(layer.SpriteName);
                                if(sprite != null)
                                    sc.SetSprite(sprite, i);
                                else
                                {
                                    Debug.LogWarning($"History state: could not sprite from path '{layer.SpriteName}'");
                                }
                            }
                        }
                        break;
                    case Character.CharacterType.Live2D:
                        break;
                    case Character.CharacterType.Model3D:
                        break;
                }

                cache.Add(character.name);
            }

            foreach (Character character in CharacterManager.instance.allCharacters)
            {
                if (!cache.Contains(character.name))
                    character.isVisable = false;
            }
        }

        [System.Serializable]
        public class SpriteData
        {
            public List<LayerData> layers;

            [System.Serializable]
            public class LayerData
            {
                public string SpriteName;
                public Color color;
            }


        }
    }
}