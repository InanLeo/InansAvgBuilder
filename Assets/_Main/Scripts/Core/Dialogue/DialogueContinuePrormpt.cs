using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

namespace DIALOGUE
{
    public class DialogueContinuePrormpt : MonoBehaviour
    {
        private RectTransform root;

        [SerializeField] private Animator anim;
        [SerializeField] private TextMeshProUGUI tmpro;
        public bool CanShowPrormpt = true;

        public bool isShowing => anim.gameObject.activeSelf;

        void Start()
        {
            root = GetComponent<RectTransform>();
        }

        // Update is called once per frame
        void Update()
        {

        }

        public void Show()
        {
            if (CanShowPrormpt)
            {


                if (tmpro.text == string.Empty)
                {
                    if (isShowing)
                        Hide();
                    return;
                }

                tmpro.ForceMeshUpdate();

                if (tmpro.textInfo.characterCount == 0) { Hide(); return; }
                root ??= GetComponent<RectTransform>();
                anim.gameObject.SetActive(true);
                root.transform.SetParent(tmpro.transform);

                TMP_CharacterInfo finalCharacter = tmpro.textInfo.characterInfo[tmpro.textInfo.characterCount - 1];

                Vector3 targetPos = finalCharacter.bottomRight;
                float characterWidth = finalCharacter.pointSize * 0.5f;

                targetPos = new Vector3(targetPos.x + characterWidth, targetPos.y, 0);

                root.localPosition = targetPos;
            }
        }

        public void Hide()
        {
            anim.gameObject.SetActive(false);
        }
    }
}
