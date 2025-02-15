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
        public float CharacterSpeakingSpeed;

        public Color nameColor;
        public Color dialogueColor;

        public TMP_FontAsset nameFont;
        public TMP_FontAsset dialogueFont;

        public float nameFontSize;
        public float dialogueFontSize;
        

        [SerializedDictionary("Path/ID", "Sprite")]
        public SerializedDictionary<string, Sprite> sprites = new SerializedDictionary<string, Sprite>();

        public CharacterConfigData Copy()
        {
            CharacterConfigData result = new CharacterConfigData();

            result.name = name;
            result.alias = alias;
            result.characterType = characterType;
            result.nameFont = nameFont;
            result.dialogueFont = dialogueFont;
            result.CharacterSpeakingSpeed = CharacterSpeakingSpeed;

            result.nameColor = new Color(nameColor.r, nameColor.g, nameColor.b,nameColor.a);
            result.dialogueColor = new Color(dialogueColor.r, dialogueColor.g, dialogueColor.b, dialogueColor.a);

            result.nameFontSize = nameFontSize;
            result.dialogueFontSize = dialogueFontSize;

            result.sprites = sprites;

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
                result.CharacterSpeakingSpeed = 1;

                result.nameColor = defaultColor;
                result.dialogueColor = defaultColor;

                result.dialogueFontSize = DialogueSystem.instance.config.defualtDialogueFontSize;
                result.nameFontSize = DialogueSystem.instance.config.defualtNameFontSize;

                return result;
            }
        }
    }
}


