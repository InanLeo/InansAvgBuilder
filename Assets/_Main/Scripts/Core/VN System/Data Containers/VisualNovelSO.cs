using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "Visual Novel Configuration",menuName = "Dialogue System/Visual novel Configuration Asset") ]
public class VisualNovelSO : ScriptableObject
{
    // Start is called before the first frame update
    public TextAsset StartingFile;

    public TextAsset FlowChartChoice;
}
