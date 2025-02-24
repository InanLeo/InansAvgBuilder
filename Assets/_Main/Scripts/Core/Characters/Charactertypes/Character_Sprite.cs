using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using System;
using System.Linq;
using DG.Tweening;

namespace CHARACTERS
{
    public class Character_Sprite : Character
    {
        private const string SPRITE_RENDERER_PARENT_NAME = "Renderers";
        private const string SPRITSHEET_DEFAULT_SHEETNAME = "Default";
        private const char SPRITESHEET_TEX_SPRITE_DILIMIITER = '-';

        private CanvasGroup rootCG => root.GetComponent<CanvasGroup>();

        public List<CharacterSpriteLayer> layers = new List<CharacterSpriteLayer>();

        private string artAssetDircetory = "";

        public override bool isVisable
        {
            get { return isRevealing || rootCG.alpha == 1; }
            set
            {
                if (value)
                {
                    rootCG.alpha = 1;
                }
                else
                {
                    rootCG.alpha = 0;
                }
            }
        }

        public Character_Sprite(string name, CharacterConfigData config, GameObject prefab, string rootAssetsFolder) : base(name, config, prefab)
        {
            rootCG.alpha = ENABLE_ON_START ? 1 : 0;
           

            artAssetDircetory = rootAssetsFolder + "/Images";

            GetLayers();

            // Debug.Log($"created a sprite character '{name}'");
        }

        private void GetLayers()
        {
            Transform rendererRoot = animator.transform.Find(SPRITE_RENDERER_PARENT_NAME);

            if (rendererRoot == null)
                return;

            for(int i = 0; i < rendererRoot.transform.childCount; i++)
            {
                Transform child = rendererRoot.transform.GetChild(i);

                Image rendererImage = child.GetComponentInChildren<Image>();

                if(rendererImage != null)
                {
                    CharacterSpriteLayer layer = new CharacterSpriteLayer(rendererImage, i);
                    layers.Add(layer);
                    child.name = $"Layer: {i}";
                }
            }

        }

        public void SetSprite(Sprite sprite, int layer = 0)
        {
            layers[layer].SetSprite(sprite);
        }

        public void SetMaterial(Material material, int layer = 0)
        {
            layers[layer].SetMaterial(material);
        }

        public Sprite GetSprite(string spriteName)
        {
            if (config.sprites.Count > 0)
            {
                if (config.sprites.TryGetValue(spriteName, out Sprite sprite))
                    return sprite;

            }

            throw new KeyNotFoundException($"Sprite '{spriteName}' not found.");
        }

        public Material GetMaterial(string materialName)
        {
            if (config.material.Count > 0)
            {
                if (config.material.TryGetValue(materialName, out Material material))
                    return material;

            }

            throw new KeyNotFoundException($"Sprite '{materialName}' not found.");
        }

        public Coroutine TransitionSpreite(Sprite sprite, int layer = 0, float speed = 1)
        {
            CharacterSpriteLayer spriteLayer = layers[layer];

            return spriteLayer.TransitionSprite(sprite, speed);
        }

        public override IEnumerator ShowingOrHiding(bool show)
        {
            float targetAlpha = show ? 1f : 0;

            CanvasGroup self = rootCG;

            while(self.alpha != targetAlpha)
            {
               
                self.DOFade(targetAlpha, 0.5f).SetAutoKill(true);
                yield return null;
            }
            
            co_revealing = null;
            co_hiding = null;
        }

        public override void SetColor(Color color)
        {
            
            base.SetColor(color);

            color = DisplayColor;

            foreach(CharacterSpriteLayer layer in layers)
            {
                layer.StopChangingColor();
                layer.SetColor(color);
            }
        }

        public override IEnumerator ChangingColor(Color color, float speed)
        {
            foreach(CharacterSpriteLayer layer in layers)
            {
                layer.TransitionColor(color, speed);
            }

            yield return null;

            while(layers.Any(l => l.isChangingColor))
            {
                yield return null;
            }

            co_changingColor = null;
        }

        public override IEnumerator Highlighting(bool highlight, float speedMutiplier, bool immediate = false)
        {
            Color targetColor = DisplayColor;

            foreach(CharacterSpriteLayer layer in layers)
            {
                if (immediate)
                {
                    layer.SetColor(DisplayColor);
                }
                else
                {
                    layer.TransitionColor(targetColor, speedMutiplier);
                }
                
            }

            yield return null;

            while (layers.Any(l => l.isChangingColor))
            {
                yield return null;
            }

            co_highlighting = null;
        }

        public override IEnumerator FaceDirection(bool faceLeft, float speedMultiper, bool immediate)
        {
            foreach(CharacterSpriteLayer layer in layers)
            {
                if (faceLeft)
                {
                    layer.FaceLeft(speedMultiper, immediate);
                }
                else
                {
                    layer.FaceRight(speedMultiper, immediate);
                }
                yield return null;

                while (layers.Any(l => l.isFlipping))
                    yield return null;

                co_flipping = null;

            }
        }

        public override void OnReceiveCastingExpression(int layer, string expression)
        {
            Sprite sprite = GetSprite(expression);

            if (sprite == null)
            {
                Debug.LogWarning($"{expression} could not be found for character'{name}'");
                return;
            }
            TransitionSpreite(sprite, layer);
        }
    }
}
