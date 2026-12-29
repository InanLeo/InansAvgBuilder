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

        private Coroutine co_changingColor = null;
        public bool isChangingColor => co_changingColor != null;

        private Coroutine co_flipping = null;
        public bool isFlipping => co_flipping != null;
        private bool isFacingLeft = Character.DEFAULT_ORIENTION_IS_FACEING_LEFT;

        public CharacterSpriteLayer(Image defaultRenderer, int layer = 0)
        {
            renderer = defaultRenderer;
            this.layer = layer;
        }

#if UNITY_EDITOR
        internal void ApplyStageFacing(bool left)
        {
            isFacingLeft = left;
            renderer.transform.localScale = new Vector3(left ? 1 : -1, 1, 1);
        }
#endif

        public void SetSprite(Sprite sprite)
        {
            renderer.sprite = sprite;
        }

        public void SetMaterial(Material material)
        {
            renderer.material = material;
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
                characterManager.StopCoroutine(co_levelingAlphas);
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

            co_levelingAlphas = null;
        }

        public void SetColor(Color color)
        {
            renderer.color = color;

            foreach(CanvasGroup oldCG in oldRenderers)
            {
                oldCG.GetComponent<Image>().color = color;
            }
        }

        public Coroutine TransitionColor(Color color, float speed)
        {
            if (isChangingColor)
            {
                characterManager.StopCoroutine(co_changingColor);
            }

            co_changingColor = characterManager.StartCoroutine(ChangingColor(color, speed));

            return co_changingColor;
        }

        public void StopChangingColor()
        {
            if (!isChangingColor)
                return;

            characterManager.StopCoroutine(co_changingColor);

            co_changingColor = null;
        }

        private IEnumerator ChangingColor(Color color, float speedMultiplier)
        {
            Color oldColor = renderer.color;
            List<Image> oldImages = new List<Image>();

            foreach(var oldCG in oldRenderers)
            {
                oldImages.Add(oldCG.GetComponent<Image>());

            }

            float colorPrecent = 0;

            while (colorPrecent < 1)
            {
                colorPrecent += DEFAULT_TRANSITON_SPEED * speedMultiplier * Time.deltaTime;

                renderer.color = Color.Lerp(oldColor, color, colorPrecent); //dotween update

                for(int i = oldImages.Count -1; i >= 0; i++)
                {
                    Image image = oldImages[i];
                    if(image != null)
                    {
                        image.color = renderer.color;
                    }
                    else
                    {
                        oldImages.RemoveAt(i);
                    }
                }

                yield return null;
            }

            co_changingColor = null;
        }

        public Coroutine Flip(float speed = 1, bool immediate = false)
        {
            if (isFacingLeft)
                return FaceRight(speed,immediate);
            else
                return FaceLeft(speed,immediate);
        }

        public Coroutine FaceLeft(float speed = 1, bool immediate = false)
        {
            if (isFlipping)
                characterManager.StopCoroutine(co_flipping);
            isFacingLeft = true;
            co_flipping = characterManager.StartCoroutine(FaceDirection(isFacingLeft,speed,immediate));
            // Immediate completion runs before StartCoroutine returns its handle.
            if (immediate) co_flipping = null;

            return co_flipping;
        }

        public Coroutine FaceRight(float speed = 1, bool immediate = false)
        {
            if (isFlipping)
                characterManager.StopCoroutine(co_flipping);
            isFacingLeft = false;
            co_flipping = characterManager.StartCoroutine(FaceDirection(isFacingLeft, speed, immediate));
            // Immediate completion runs before StartCoroutine returns its handle.
            if (immediate) co_flipping = null;

            return co_flipping;
        }

        public IEnumerator FaceDirection(bool faceLeft, float speedMultiplier, bool immediate)
        {
            float xScale = faceLeft ? 1 : -1;
            Vector3 newScale = new Vector3(xScale, 1, 1);

            if (!immediate)
            {
                Image newRenderer = CreateRenderer(renderer.transform.parent);

                newRenderer.transform.localScale = newScale;

                transitionSpeedMuiltplier = speedMultiplier;
                TryStartLevelingAlphas();

                while (isLevelingAlphas)
                    yield return null;
            }
            else
            {
                renderer.transform.localScale = newScale;
            }

            co_flipping = null;
        }
    }
}
