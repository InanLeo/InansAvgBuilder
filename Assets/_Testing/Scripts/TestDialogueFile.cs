using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using DIALOGUE;

public class TestDialogueFile : MonoBehaviour

{
    [SerializeField] private TextAsset fileRoad = null;

    // Start is called before the first frame update
    void Start()
    {
        StartConversation();
    }

    // Update is called once per frame
    void StartConversation()
    {
        List<string> lines = FileManager.ReadTextAsset(fileRoad);

        /*
        foreach(string line in lines)
        {

            if (string.IsNullOrEmpty(line))
            {
                continue;
            }
            Debug.Log($"segmenting line '{line}'");
            DialogueLine deLine = DialogueParser.Parse(line);

            int i = 0;
            foreach(DL_DIALOGUE_DATA.DIALOGUE_SEGMENT segment in deLine.dialogues.segments)
            {
                Debug.Log($"segment [{i++}]) = '{segment.dialogues}'[signal= {segment.startSignal.ToString()}{(segment.signalDelay > 0 ? $"{segment.signalDelay}" : $"")}]");
            }

        }
        */

        DialogueSystem.instance.Say(lines);
    }
}
