using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using CHARACTERS;

using static History.CharacterData.AnimationData;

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
        public bool slotPose;
        public bool registered;
        public int sibling;
        public Vector2 anchorMin, anchorMax;
        public bool isHighlighted;
        public bool isFaceingLeft;
        public Vector3 scale;
        public Vector2 position;
        public CharacterConfigCache characterConfig;

        public string animationJSON; 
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

        public static List<CharacterData> Capture() => Capture(false);

        internal static List<CharacterData> CaptureForSlot() => Capture(true);

        private static List<CharacterData> Capture(bool slot)
        {
            List<CharacterData> characters = new List<CharacterData>();

            foreach (var character in CharacterManager.instance.allCharacters)
            {
                if (slot ? !character.root : !character.isVisable)
                    continue;

                CharacterData entry = new CharacterData();
                entry.characterName = character.name;
                entry.displayName = character.displayName;

                entry.enabled = character.isVisable;
                entry.color = character.color;
                entry.scale = slot ? character.root.localScale : character.Scale;
                if (slot)
                {
                    entry.slotPose = true;
                    entry.registered = CharacterHighlighter.Instance.characters.Contains(character);
                    entry.sibling = character.root.GetSiblingIndex();
                    entry.anchorMin = character.root.anchorMin;
                    entry.anchorMax = character.root.anchorMax;
                }
                entry.priority = character.priority;
                entry.isFaceingLeft = character.isFacingLeft;
                entry.isHighlighted = character.highlighted;
                entry.position = character.targetPosition;
                //Debug.Log($"Capturing Position: {character.targetPosition}");
                entry.characterConfig = new CharacterConfigCache(character.config);
                entry.animationJSON = GetAnimationData(character);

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
                            layerData.SpriteName = layer.renderer.sprite ? layer.renderer.sprite.name : "";
                            if (slot)
                                foreach (var pair in sc.config.sprites)
                                    if (pair.Value && pair.Value == layer.renderer.sprite)
                                    {
                                        layerData.spriteKey = pair.Key;
                                        break;
                                    }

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

        internal static bool CanRestore(List<CharacterData> data)
        {
            var names = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var actor in data)
            {
                if (actor == null || string.IsNullOrWhiteSpace(actor.characterName) || !names.Add(actor.characterName) ||
                    actor.characterConfig == null) return false;
                var animation = JsonUtility.FromJson<AnimationData>(actor.animationJSON);
                if (animation?.parameters == null) return false;
                foreach (var parameter in animation.parameters)
                    if (parameter == null || string.IsNullOrEmpty(parameter.name) ||
                        parameter.type == "Int" && !int.TryParse(parameter.value, out _) ||
                        parameter.type == "Bool" && !bool.TryParse(parameter.value, out _) ||
                        parameter.type == "Float" && !float.TryParse(parameter.value, out _)) return false;
                if (actor.characterConfig.characterType != Character.CharacterType.sprite &&
                    actor.characterConfig.characterType != Character.CharacterType.spriteSheet) return false;
                var sprites = JsonUtility.FromJson<SpriteData>(actor.dataJSON);
                if (sprites?.layers == null) return false;
                string definition = actor.slotPose ? actor.characterConfig.name : actor.characterName;
                var prefab = Resources.Load<GameObject>($"Character Art/{definition}/Character - [{definition}]");
                var animator = prefab ? prefab.GetComponentInChildren<Animator>() : null;
                var layers = animator ? animator.transform.Find("Renderers") : null;
                if (!layers || !prefab.GetComponent<CanvasGroup>() || layers.childCount < sprites.layers.Count)
                    return false;
                for (int i = 0; i < sprites.layers.Count; i++)
                {
                    var layer = sprites.layers[i];
                    var image = layers.GetChild(i).GetComponentInChildren<UnityEngine.UI.Image>();
                    if (layer == null || !image || layer.SpriteName == null) return false;
                    if (!actor.slotPose) continue;
                    if (string.IsNullOrEmpty(layer.spriteKey))
                    {
                        if ((image.sprite ? image.sprite.name : "") != layer.SpriteName) return false;
                    }
                    else if (CharacterManager.instance)
                    {
                        var config = CharacterManager.instance.GetCharacterConfig(definition, true);
                        if (!config.sprites.TryGetValue(layer.spriteKey, out var sprite) ||
                            !sprite || sprite.name != layer.SpriteName) return false;
                    }
                }
            }
            return true;
        }

        public static void Apply(List<CharacterData> data)
        {
            List<string> cache = new List<string>();

            foreach (CharacterData characterData in data)
            {
                var cast = CharacterManager.instance;
                Character character = cast.GetCharacter(characterData.characterName);
                if (character == null)
                {
                    string id = characterData.characterName;
                    if (characterData.slotPose && id != characterData.characterConfig.name)
                        id += " as " + characterData.characterConfig.name;
                    character = cast.CreateCharacter(id);
                }
                character.displayName = characterData.displayName ?? characterData.characterName;
                if (characterData.registered) CharacterHighlighter.Instance.RegisterCharacter(character);
                character.SetColor(characterData.color);

                if (characterData.isHighlighted)
                {
                    character.Highlight(immediate: true);
                }
                else
                {
                    character.UnHighlight(immediate: true);
                }

                character.SetScale(characterData.scale);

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
                if (characterData.slotPose)
                {
                    character.root.anchorMin = characterData.anchorMin;
                    character.root.anchorMax = characterData.anchorMax;
                }

                AnimationData animationData = JsonUtility.FromJson<AnimationData>(characterData.animationJSON);
                ApplyAnimationData(character,animationData);

                switch (character.config.characterType)
                {
                    case Character.CharacterType.sprite:
                    case Character.CharacterType.spriteSheet:
                        SpriteData sData = JsonUtility.FromJson<SpriteData>(characterData.dataJSON);
                        Character_Sprite sc = character as Character_Sprite;

                        for (int i = 0; i < sData.layers.Count; i++)
                        {
                            var layer = sData.layers[i];
                            if (characterData.slotPose)
                            {
                                if (!string.IsNullOrEmpty(layer.spriteKey))
                                    sc.SetSprite(sc.GetSprite(layer.spriteKey), i);
                                sc.layers[i].SetColor(layer.color);
                                continue;
                            }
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

            foreach (var entry in data)
                if (entry.slotPose)
                    CharacterManager.instance.GetCharacter(entry.characterName).root.SetSiblingIndex(entry.sibling);

            foreach (Character character in CharacterManager.instance.allCharacters)
            {
                if (!cache.Contains(character.name))
                    character.isVisable = false;
            }
        }

        private static string GetAnimationData(Character character)
        {
            Animator animator = character.animator;
            AnimationData data = new AnimationData();

            foreach (var param in animator.parameters)
            {
                if (param.type == AnimatorControllerParameterType.Trigger)
                {
                    continue;
                }

                AnimationParameter pData = new AnimationParameter { name = param.name };

                switch (param.type)
                {
                    case AnimatorControllerParameterType.Bool:
                        pData.type = "Bool";
                        pData.value = animator.GetBool(param.name).ToString();
                        break;
                    case AnimatorControllerParameterType.Float:
                        pData.type = "Float";
                        pData.value = animator.GetFloat(param.name).ToString();
                        break;
                    case AnimatorControllerParameterType.Int:
                        pData.type = "Int";
                        pData.value = animator.GetInteger(param.name).ToString();
                        break;
                }
                data.parameters.Add(pData);
            }

            return JsonUtility.ToJson(data);
        }

        private static void ApplyAnimationData(Character character, AnimationData data)
        {
            Animator animator = character.animator;
            foreach (var param in data.parameters)
            {
                switch (param.type)
                {
                    case "Bool":
                        animator.SetBool(param.name, bool.Parse(param.value));
                        break;
                    case "Float":
                        animator.SetFloat(param.name, float.Parse(param.value));
                        break;
                    case "Int":
                        animator.SetInteger(param.name, int.Parse(param.value));
                        break;
                }
            }
        }

        [System.Serializable]
        public class AnimationData
        {
            public List<AnimationParameter> parameters = new List<AnimationParameter>();
            [System.Serializable]
            public class AnimationParameter
            {
                public string name;
                public string type;
                public string value;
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
                public string spriteKey;
                public Color color;
            }


        }
    }
}