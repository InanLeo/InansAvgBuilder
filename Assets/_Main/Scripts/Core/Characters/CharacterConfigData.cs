using System.Collections;
using System.Collections.Generic;
using AYellowpaper.SerializedCollections;
using UnityEngine;
using TMPro;
using DIALOGUE;

namespace CHARACTERS
{
    [System.Serializable]
    public class CharacterConfigData
    {
        public string name;
        public string alias;
        
        public Character.CharacterType characterType;
        public float C_baseSpeed;

        public Color nameColor;
        public Color dialogueColor;

        public TMP_FontAsset nameFont;
        public TMP_FontAsset dialogueFont;

        public float nameFontSize;
        public float dialogueFontSize;

        public float spriteScale = 1;
        

        [SerializedDictionary("Path/ID", "Sprite")]
        public SerializedDictionary<string, Sprite> sprites = new SerializedDictionary<string, Sprite>();

        [SerializedDictionary("Path/ID", "Material")]
        public SerializedDictionary<string, Material> material = new SerializedDictionary<string, Material>();

        public CharacterConfigData Copy()
        {
            CharacterConfigData result = new CharacterConfigData();

            result.name = name;
            result.alias = alias;
            result.characterType = characterType;
            result.nameFont = nameFont;
            result.dialogueFont = dialogueFont;
            result.C_baseSpeed = C_baseSpeed;

            result.nameColor = new Color(nameColor.r, nameColor.g, nameColor.b,nameColor.a);
            result.dialogueColor = new Color(dialogueColor.r, dialogueColor.g, dialogueColor.b, dialogueColor.a);

            result.nameFontSize = nameFontSize;
            result.dialogueFontSize = dialogueFontSize;

            result.sprites = sprites;

            result.material = material;

            result.spriteScale = spriteScale;

            return result;
        }

        private static Color defaultColor => DialogueSystem.instance.config.defaultTextColor;

        private static TMP_FontAsset defaultFont => DialogueSystem.instance.config.defaultFont;

        public static CharacterConfigData DefaultData
        {
            get
            {
                CharacterConfigData result = new CharacterConfigData();

                result.name = "";
                result.alias = "";
                result.characterType = Character.CharacterType.Text;

                result.nameFont = defaultFont;
                result.dialogueFont = defaultFont;
                result.C_baseSpeed = 1;

                result.nameColor = defaultColor;
                result.dialogueColor = defaultColor;

                result.spriteScale = 1;

                result.dialogueFontSize = DialogueSystem.instance.config.defualtDialogueFontSize;
                result.nameFontSize = DialogueSystem.instance.config.defualtNameFontSize;

                return result;
            }
        }
    }
}


