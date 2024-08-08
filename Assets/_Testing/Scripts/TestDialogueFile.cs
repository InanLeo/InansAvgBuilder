using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using DIALOGUE;
using CHARACTERS;

public class TestDialogueFile : MonoBehaviour

{
    [SerializeField] private TextAsset fileRoad = null;

    // Start is called before the first frame update
    void Start()
    {
        StartConversation();
        
    }
    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Space))
        {
            Character character = CharacterManager.instance.GetCharacter("Raelin");
            character.isVisable = true;
            Debug.Log(character.isVisable);
        }
    }

    // Update is called once per frame
    void StartConversation()
    {
        List<string> lines = FileManager.ReadTextAsset(fileRoad);

        /* testing of the dialogue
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

        /* testing if all the speaker system is working 
         
        for (int i = 0; i < lines.Count; i++)
        {

            string line = lines[i];

            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }
            DialogueLine dl = DialogueParser.Parse(line);

            Debug.Log($"{dl.speaker.charName} as [{(dl.speaker.castName != string.Empty ? dl.speaker.castName : dl.speaker.charName)}]at {dl.speaker.castPosition}");

            List<(int l, string ex)> expr = dl.speaker.castExpression;
            for(int c =0; c < expr.Count; c++)
            {
                Debug.Log($"[Layer[{expr[c]}] = '{expr[c]}']");
            }
        }
       

        foreach (string line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            DialogueLine dl = DialogueParser.Parse(line);

            for(int i = 0; i < dl.commandData.commands.Count; i++)
            {
                DL_COMMAND_DATA.Command command = dl.commandData.commands[i];
                Debug.Log($"Command [{i}]'{command.name}' has argument[{string.Join(",", command.arguments)})");
            }
        }

         */




        DialogueSystem.instance.Say(lines);
    }
}
