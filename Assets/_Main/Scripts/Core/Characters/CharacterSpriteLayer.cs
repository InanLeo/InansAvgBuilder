using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using System.Linq;

namespace CHARACTERS
{
    public class CharacterSpriteLayer
    {

        private CharacterManager characterManager => CharacterManager.instance;

        private const float DEFAULT_TRANSITON_SPEED = 3f;
        private float transitionSpeedMuiltplier = 1f;

        public int layer { get; private set;} = 0;

        public Image renderer { get; private set; } = null;

        public CanvasGroup rendererCG => renderer.GetComponent<CanvasGroup>();

        private List<CanvasGroup> oldRenderers = new List<CanvasGroup>();

        private Coroutine co_transitioningLayer = null;
        public bool isTransitioningLayer => co_transitioningLayer != null;

        private Coroutine co_levelingAlphas = null;
        public bool isLevelingAlphas => co_levelingAlphas != null;

        public CharacterSpriteLayer(Image defaultRenderer, int layer = 0)
        {
            renderer = defaultRenderer;
            this.layer = layer;
        }

        public void SetSprite(Sprite sprite)
        {
            renderer.sprite = sprite;
        }

        public Coroutine TransitionSprite(Sprite sprite, float speed = 1)
        {
            if(sprite == renderer.sprite)
            {
                return null;
            }
            if (isTransitioningLayer)
            {
                characterManager.StopCoroutine(co_transitioningLayer);
            }

            co_transitioningLayer = characterManager.StartCoroutine(TransitioningSprite(sprite, speed));
            return co_transitioningLayer;

        }

        private IEnumerator TransitioningSprite(Sprite sprite, float speedMultiplier)
        {
            transitionSpeedMuiltplier = speedMultiplier;

            Image newRenderer = CreateRenderer(renderer.transform.parent);

            newRenderer.sprite = sprite;

            yield return TryStartLevelingAlphas();

            co_transitioningLayer = null;
        }

        private Image CreateRenderer(Transform parent)
        {
            Image newRenderer = Object.Instantiate(renderer, parent);

            oldRenderers.Add(rendererCG);

            newRenderer.name = renderer.name;
            renderer = newRenderer;
            renderer.gameObject.SetActive(true);
            rendererCG.alpha = 0;

            return newRenderer;
        }

        private Coroutine TryStartLevelingAlphas()
        {
            if (isLevelingAlphas)
            {
                return co_levelingAlphas;
            }

            co_levelingAlphas = characterManager.StartCoroutine(RunAlphaLeveling());

            return co_levelingAlphas;
        }

        private IEnumerator RunAlphaLeveling()
        {
            float speed = DEFAULT_TRANSITON_SPEED * transitionSpeedMuiltplier * Time.deltaTime;
            while (rendererCG.alpha < 1 || oldRenderers.Any(oldCG => oldCG.alpha > 0))
            {
                rendererCG.alpha = Mathf.MoveTowards(rendererCG.alpha, 1, speed);//dotween update

                for(int i = oldRenderers.Count - 1; i >= 0; i--)
                {
                    CanvasGroup oldCG = oldRenderers[i];
                    oldCG.alpha = Mathf.MoveTowards(rendererCG.alpha, 0, speed);//dotween update


                    if(oldCG.alpha <= 0)
                    {
                        oldRenderers.RemoveAt(i);
                        Object.Destroy(oldCG.gameObject);

                    }
                }

                yield return null;
            }

            co_transitioningLayer = null;
        }
    }
}
