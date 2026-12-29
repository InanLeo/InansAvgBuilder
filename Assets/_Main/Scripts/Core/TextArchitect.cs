using System.Collections;
using UnityEngine;
using TMPro;

public class TextArchitect
{


    private TextMeshProUGUI tmpro_ui;
    private TextMeshPro tmpro_world;

    public TMP_Text tmpro => tmpro_ui != null ? tmpro_ui : tmpro_world;

    public string currentText => tmpro.text;

    public string targetText { get; private set; } = "";

    public string preText { get; private set; } = "";
    private int preTextLength = 0;

    public string fulltargetText => preText + targetText;

    public enum Buildmethod
    {
        instant,
        typewriter,
        fade
    }

    public Buildmethod buildmethod = Buildmethod.typewriter;

    public enum FadeMode
    {
        LeftToRight,
        CenterOutward,
    }

    public FadeMode fadeMode = FadeMode.LeftToRight;

    public Color textColor
    {
        get { return tmpro.color; }
        set { tmpro.color = value; }
    }

    private float _speed; // 缓存值
    private bool _needsUpdate = true; // 追踪是否需要更新

    public float baseSpeed
    {
        get => _baseSpeed;
        set
        {
            _baseSpeed = value;
            _needsUpdate = true;
        }
    }

    private float _baseSpeed = 1f;

    public float speedMultiplier
    {
        get => _speedMultiplier;
        set
        {
            _speedMultiplier = value;
            _needsUpdate = true;
        }
    }

    private float _speedMultiplier = 0.5f;

    public float CharacterMod
    {
        get => _CharacterMod;
        set
        {
            _CharacterMod = value;
            _needsUpdate = true;
        }
    }

    private float _CharacterMod = 1f;

    public float speed
    {
        get
        {
            if (_needsUpdate)
            {
                _speed = _baseSpeed * _speedMultiplier * _CharacterMod;
                _needsUpdate = false;
            }

            return _speed;
        }
    }

    public int characterPerCycle
    {
        get
        {
            return speed <= 2f ? characterMultiplier :
                speed <= 2.5f ? characterMultiplier * 2 : characterMultiplier * 3;
        }
    }

    public int characterMultiplier = 1;


    public bool hurryUp = false;

    public TextArchitect(TextMeshProUGUI tmpro_ui)
    {
        this.tmpro_ui = tmpro_ui;
    }

    public TextArchitect(TextMeshPro tmpro_world)
    {
        this.tmpro_world = tmpro_world;
    }

    public Coroutine Build(string text)
    {
        preText = "";
        targetText = text;

        Stop();

#if UNITY_EDITOR
        BuildRevision++;
#endif
        buildProcess = tmpro.StartCoroutine(Building());
        return buildProcess;
    }

    public Coroutine Append(string text)
    {
        preText = tmpro.text;
        targetText = text;

        Stop();

#if UNITY_EDITOR
        BuildRevision++;
#endif
        buildProcess = tmpro.StartCoroutine(Building());
        return buildProcess;
    }

    private Coroutine buildProcess = null;
    public bool isBuilding => buildProcess != null;

    public void Stop()
    {
        var handle = buildProcess;
        if (handle == null)
            return;

        // The TMP host can be destroyed before its session during scene unload.
        buildProcess = null;
        var host = tmpro;
        if (host != null)
            host.StopCoroutine(handle);
    }

    IEnumerator Building()
    {
        Prepare();

        switch (buildmethod)
        {
            case Buildmethod.typewriter:
                yield return Build_Typewriter();
                break;
            case Buildmethod.fade:
                yield return Build_Fade();
                break;

        }

        OnComplete();

    }

    private void OnComplete()
    {
        buildProcess = null;
        hurryUp = false;

    }

#if UNITY_EDITOR
    internal long BuildRevision { get; private set; }
    internal bool OwnsBuild(Coroutine handle) => handle != null && buildProcess == handle;

#endif
    internal void RestoreSegment(string prefix, string text)
    {
#if UNITY_EDITOR
        BuildRevision++;
#endif
        preText = prefix;
        targetText = text;
        Prepare_Instant();
        OnComplete();
    }

    public void ForceComplete()
    {
        switch (buildmethod)
        {
            case Buildmethod.typewriter:
                tmpro.maxVisibleCharacters = tmpro.textInfo.characterCount;
                break;
            case Buildmethod.fade:
                tmpro.ForceMeshUpdate();
                break;
        }

        Stop();
        OnComplete();
    }

    private void Prepare()
    {
        switch (buildmethod)
        {
            case Buildmethod.instant:
                Prepare_Instant();
                break;

            case Buildmethod.typewriter:
                Prepare_Typewriter();
                break;

            case Buildmethod.fade:
                Prepare_Fade();
                break;

        }
    }

    private void Prepare_Instant()
    {
        tmpro.color = tmpro.color;
        tmpro.text = fulltargetText;
        tmpro.ForceMeshUpdate();
        tmpro.maxVisibleCharacters = tmpro.textInfo.characterCount;
    }

    private void Prepare_Typewriter()
    {
        tmpro.color = tmpro.color;
        tmpro.maxVisibleCharacters = 0;
        tmpro.text = preText;

        if (tmpro.text != "")
        {
            tmpro.ForceMeshUpdate();
            tmpro.maxVisibleCharacters = tmpro.textInfo.characterCount;
        }

        tmpro.text += targetText;
        tmpro.ForceMeshUpdate();
    }

    private void Prepare_Fade()
    {
        tmpro.text = preText;
        if (preText != "")
        {
            tmpro.ForceMeshUpdate();
            preTextLength = tmpro.textInfo.characterCount;
        }
        else
            preTextLength = 0;


        tmpro.text += targetText;

        tmpro.maxVisibleCharacters = int.MaxValue;
        tmpro.ForceMeshUpdate();

        TMP_TextInfo textInfo = tmpro.textInfo;

        Color colorVisable = new Color(textColor.r, textColor.g, textColor.b, 1);
        Color colorHidden = new Color(textColor.r, textColor.g, textColor.b, 0);

        Color32[] vertexColors = textInfo.meshInfo[textInfo.characterInfo[0].materialReferenceIndex].colors32;

        for (int i = 0; i < textInfo.characterCount; i++)
        {
            TMP_CharacterInfo charInfo = textInfo.characterInfo[i];

            if (!charInfo.isVisible)
                continue;

            if (i < preTextLength)
            {
                for (int v = 0; v < 4; v++)
                {
                    vertexColors[charInfo.vertexIndex + v] = colorVisable;
                }
            }
            else
            {
                for (int v = 0; v < 4; v++)
                {
                    vertexColors[charInfo.vertexIndex + v] = colorHidden;
                }
            }
        }

        tmpro.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32);
    }

    private IEnumerator Build_Typewriter()
    {
        while (tmpro.maxVisibleCharacters < tmpro.textInfo.characterCount)
        {
            tmpro.maxVisibleCharacters += hurryUp ? characterPerCycle * 5 : characterPerCycle;

            yield return new WaitForSeconds(0.015f / speed);
        }
    }

    private IEnumerator Build_Fade()
    {
        int minRange = preTextLength;
        int maxRange = minRange + 1;
        int currentRadius = 0;

        byte alphaThreshold = 15;
        TMP_TextInfo textInfo = tmpro.textInfo;
        Color32[] vertexColors = textInfo.meshInfo[textInfo.characterInfo[0].materialReferenceIndex].colors32;
        float[] alphas = new float[textInfo.characterCount];

        while (minRange < textInfo.characterCount) // 确保所有字符最终都会显现
        {
            float fadeSpeed = ((hurryUp ? characterPerCycle * 5 : characterPerCycle) * speed) * 4f;

            if (fadeMode == FadeMode.CenterOutward)
            {
                int center = (preTextLength + textInfo.characterCount) / 2;
                int leftIndex = center - currentRadius;
                int rightIndex = center + currentRadius;

                bool fadedAny = false;
                if (leftIndex >= preTextLength)
                {
                    fadedAny |= FadeCharacter(leftIndex, fadeSpeed, vertexColors, alphas, ref minRange);
                }

                if (rightIndex < textInfo.characterCount)
                {
                    fadedAny |= FadeCharacter(rightIndex, fadeSpeed, vertexColors, alphas, ref minRange);
                }

                if (fadedAny)
                {
                    currentRadius++; // 只有当字符淡入时，才增加半径
                }
            }
            else // 默认从左到右
            {
                for (int i = minRange; i < maxRange; i++)
                {
                    FadeCharacter(i, fadeSpeed, vertexColors, alphas, ref minRange);
                }
            }

            tmpro.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32);

            bool lastCharacterIsInvisible = !textInfo.characterInfo[maxRange - 1].isVisible;
            if (alphas[maxRange - 1] > alphaThreshold || lastCharacterIsInvisible)
            {
                if (maxRange < textInfo.characterCount)
                {
                    maxRange++;
                }
                else if (alphas[maxRange - 1] >= 255 || lastCharacterIsInvisible)
                {
                    break;
                }
            }

            yield return new WaitForEndOfFrame();
        }
    }

    private bool FadeCharacter(int index, float fadeSpeed, Color32[] vertexColors, float[] alphas, ref int minRange)
    {
        TMP_CharacterInfo charInfo = tmpro.textInfo.characterInfo[index];
        if (!charInfo.isVisible) return false;

        alphas[index] = Mathf.MoveTowards(alphas[index], 255, fadeSpeed);
        for (int v = 0; v < 4; v++)
        {
            vertexColors[charInfo.vertexIndex + v].a = (byte)alphas[index];
        }

        if (alphas[index] >= 255)
        {
            minRange++;
            return true;
        }

        return false;
    }
}
