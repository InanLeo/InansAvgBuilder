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

    public enum Buildmethod { instant, typewriter, fade}
    public Buildmethod buildmethod = Buildmethod.typewriter;

    public Color textColor { get { return tmpro.color; }set { tmpro.color = value; } }

    public float speed { get { return baseSpeed * speedMultiplier; } set { speedMultiplier = value; } }
    private const float baseSpeed = 1;
    private float speedMultiplier = 1;

    public int characterMultiplier = 1;
    

    public bool hurryUp = false; 
}
