using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using DIALOGUE;
using TMPro;
using DG.Tweening;


namespace CHARACTERS
{
    public abstract class Character
    {
        //const virables
        internal static readonly object ChapterTween = new object();
        public const bool ENABLE_ON_START = false;
        private const float UNHIGHLIGHT_DARKEN_STENGTH = 0.65f;
        public const bool DEFAULT_ORIENTION_IS_FACEING_LEFT = true;

        public string name = "";
        public string displayName = "";
        public RectTransform root = null;
        public Animator animator;


        //color related
        public Color color { get; protected set; } = Color.white;
        protected Color DisplayColor => highlighted ? highlightedColor : unHighlightedColor;
        protected Color highlightedColor => color;
        protected Color unHighlightedColor => new Color(color.r*UNHIGHLIGHT_DARKEN_STENGTH, color.g * UNHIGHLIGHT_DARKEN_STENGTH, color.b * UNHIGHLIGHT_DARKEN_STENGTH, color.a);
        public bool highlighted { get; protected set; } = true;
        private bool facingLeft = DEFAULT_ORIENTION_IS_FACEING_LEFT;

        public Vector3 Scale;
        //layer related
        public int priority { get; protected set; }

        public Vector2 targetPosition { get; private set; }

        //other class
        public CharacterConfigData config;

        protected CharacterManager characterManager => CharacterManager.instance;

        public DialogueSystem dialogueSystem => DialogueSystem.instance;

        //Coroutines
        protected Coroutine co_revealing, co_hiding;
        protected Coroutine co_moving;
        protected Coroutine co_changingColor;
        protected Coroutine co_highlighting;
        protected Coroutine co_flipping;

        //coroutines checkers
        public bool isRevealing => co_revealing != null;
        public bool isHiding => co_hiding != null;
        public bool isMoving => co_moving != null;
        public bool isChangingColor => co_changingColor != null;
        public bool isHighlighting => (highlighted && co_highlighting != null);
        public bool isUnHighlighting => (!highlighted && co_highlighting != null);
        public bool isFlipping => co_flipping != null;

        //bools
        public virtual bool isVisable { get; set; }
        public bool isFacingLeft => facingLeft;
        public bool isFacingRight => !facingLeft;



        public Character(string name, CharacterConfigData config, GameObject prefab)
        {
            this.name = name;
            displayName = name;
            this.config = config;

            if(prefab != null)
            {
                GameObject ob = Object.Instantiate(prefab, characterManager.characterpanel);
                ob.name = characterManager.FormatCharacterPath(characterManager.characterPrefabNameFormat, name);
                ob.SetActive(true);
                root = ob.GetComponent<RectTransform>();
                animator = root.GetComponentInChildren<Animator>();
            }
        }

        public Coroutine Say(string dialogue) => Say(new List<string> { dialogue });
        
        public Coroutine Say(List<string> dialogue)
        {
            
            dialogueSystem.ShowSpeakerName(displayName);
            UpdateTextCustomizationOnScreen();
            return dialogueSystem.Say(dialogue);
        }

        public void SetNameColor(Color color) => config.nameColor = color;
        public void SetDialogueColor(Color color) => config.dialogueColor = color;

        public void SetNameFont(TMP_FontAsset font) => config.nameFont = font;
        public void SetDialogueFont(TMP_FontAsset font) => config.dialogueFont = font;

        public void ResetConfigurationData() => config = CharacterManager.instance.GetCharacterConfig(name, getOriginal : true);
        public void UpdateTextCustomizationOnScreen() => dialogueSystem.ApplySpeakerDataToDialogueContainer(config);


        

        public virtual Coroutine Show()
        {
            if (isRevealing)
            {
                characterManager.StopCoroutine(co_revealing);
            }

            if (isHiding)
            {
                characterManager.StopCoroutine(co_hiding);
            }

            co_revealing = characterManager.StartCoroutine(ShowingOrHiding(true));

            return co_revealing;

        }

        public virtual Coroutine Hide()
        {
            if (isHiding)
            {
                characterManager.StopCoroutine(co_hiding);
            }

            if (isRevealing)
            {
                characterManager.StopCoroutine(co_revealing);
            }

            co_hiding = characterManager.StartCoroutine(ShowingOrHiding(false));

            return co_hiding;
        }

        public virtual IEnumerator ShowingOrHiding(bool show)
        {
            Debug.Log("show/hide connot be called from a base character type.");
            yield return null;
        }

        public virtual void SetPosition(Vector2 position)
        {
            if(root == null)
            {
                return;
            }
            (Vector2 minAnchorTarget, Vector2 maxAnchortarget) = ConvertUIPositionToRelativeCharacterTargets(position);

            root.anchorMin = minAnchorTarget;
            root.anchorMax = maxAnchortarget;

            targetPosition = position;
        }

        public virtual void Destory()
        {
            Destory();
        }
        public virtual void SetScale(Vector3 size)
        {
            if (root == null)
            {
                return;
            }

            root.localScale = size;
            Scale = size;

        }

        public virtual void MovetoScale(Vector3 size)
        {
            if (root == null)
            {
                return;
            }

            root.DOScale(size, 0.5f).SetId(ChapterTween).SetLink(root.gameObject);
        }



        public virtual Coroutine MovetoPosition(Vector2 position, float speed = 2f, bool smooth = false)
        {
            if(root == null)
               return null;
            
            if (isMoving)
                characterManager.StopCoroutine(co_moving);

            co_moving = characterManager.StartCoroutine(MovingToPosition(position, speed, smooth));

            targetPosition = position;

            return co_moving;
        }

        private IEnumerator MovingToPosition(Vector2 position, float speed, bool smooth)
        {
            (Vector2 minAnchorTarget, Vector2 maxAnchortarget) = ConvertUIPositionToRelativeCharacterTargets(position);
            Vector2 padding = root.anchorMax - root.anchorMin;

            while(root.anchorMin != minAnchorTarget || root.anchorMax != maxAnchortarget)
            {
                root.anchorMin = smooth ?
                    Vector2.Lerp(root.anchorMin, minAnchorTarget, speed * Time.deltaTime)
                    : Vector2.MoveTowards(root.anchorMin, minAnchorTarget, speed * Time.deltaTime * 0.35f); //place to switch to animation

                root.anchorMax = root.anchorMin + padding;

                if(smooth & Vector2.Distance(root.anchorMin, minAnchorTarget) <= 0.001f)
                {
                    root.anchorMin = minAnchorTarget;
                    root.anchorMax = maxAnchortarget;
                    break;
                }

                yield return null;
            }

            //Debug.Log("done moving");

            co_moving = null; 
        }

        protected (Vector2, Vector2) ConvertUIPositionToRelativeCharacterTargets(Vector2 position)
        {
            Vector2 padding = root.anchorMax - root.anchorMin;

            float maxX = 1f - padding.x;
            float maxY = 1f - padding.y;

            Vector2 minAnchorTarget = new Vector2(maxX * position.x, maxY * position.y);
            Vector2 maxAnchorTarget = minAnchorTarget + padding;

            return (minAnchorTarget, maxAnchorTarget);
        }


#if UNITY_EDITOR
        // Called only on a dedicated stage actor with no legacy motion or highlights in flight.
        internal void ApplyStagePose(bool left, bool lit, Vector2? position, RectTransform prefab)
        {
            facingLeft = left;
            highlighted = lit;
            SetColor(color);
            root.anchorMin = prefab.anchorMin;
            root.anchorMax = prefab.anchorMax;
            if (position.HasValue)
                SetPosition(position.Value);
            else
                targetPosition = default;
        }
#endif

        public virtual void SetColor(Color color)
        {
            this.color = color;
        }

        public Coroutine TransitionColor(Color color, float speed = 1)
        {
            this.color = color;

            if (isChangingColor)
            {
                characterManager.StopCoroutine(co_changingColor);
            }

            co_changingColor = characterManager.StartCoroutine(ChangingColor(DisplayColor,speed));

            return co_changingColor;
        }

        public virtual IEnumerator ChangingColor(Color color, float speed)
        {
            Debug.Log("color changing is not applicable on this character type");
            yield return null;
        }

        public Coroutine Highlight(float speed = 1f, bool immediate = false)
        {
            if (isHighlighting )
                characterManager.StopCoroutine(co_highlighting);

            if (isUnHighlighting)
                characterManager.StopCoroutine(co_highlighting);

            highlighted = true;
            co_highlighting = characterManager.StartCoroutine(Highlighting(highlighted, speed,immediate));

            return co_highlighting;
        }


        public Coroutine UnHighlight(float speed = 1f, bool immediate = false)
        {
            if (isUnHighlighting)
                characterManager.StopCoroutine(co_highlighting);

            if (isHighlighting)
                characterManager.StopCoroutine(co_highlighting);

            highlighted = false;
            co_highlighting = characterManager.StartCoroutine(Highlighting(highlighted, speed,immediate));

            return co_highlighting;
        }

        public virtual IEnumerator Highlighting(bool highlight, float speedMutiplier, bool immediate = false)
        {
            Debug.Log("highlighting is not available on this character type");
            yield return null;
        }

        public Coroutine Flip(float speed = 1, bool immediate = false)
        {
            if (isFacingLeft)
                return FaceRight(speed,immediate);
            else
                return FaceLeft(speed,immediate);
        }

        public Coroutine FaceLeft(float speed = 1 , bool immediate = false)
        {
            if (isFlipping)
                characterManager.StopCoroutine(co_flipping);

            facingLeft = true;
            co_flipping = characterManager.StartCoroutine(FaceDirection(facingLeft, speed, immediate));

            return co_flipping;
        }

        public Coroutine FaceRight(float speed = 1, bool immediate = false)
        {
            if (isFlipping)
                characterManager.StopCoroutine(co_flipping);

            facingLeft = false;
            co_flipping = characterManager.StartCoroutine(FaceDirection(facingLeft, speed, immediate));

            return co_flipping;
        }

        public virtual IEnumerator FaceDirection(bool faceLeft, float speedMultiper, bool immediate)
        {
            Debug.Log("flipping is not available on this character type");
            yield return null;
        }

        public void SetPriority(int priority, bool autoSortCharactersOnUI = true)
        {
            this.priority = priority;

            if (autoSortCharactersOnUI)
            {
                characterManager.SortChracters();
            }
               
        }

        public void Animate(string animation)
        {
            animator.SetTrigger(animation);
        }

        public void Animate(string animation, bool state)
        {
            animator.SetBool(animation, state);

        }

        public virtual void OnReceiveCastingExpression(int layer, string expression)
        {
            return;
        }

        public enum CharacterType
        {
            Text,
            sprite,
            spriteSheet,
            Live2D,
            Model3D,
        }


    }
}
