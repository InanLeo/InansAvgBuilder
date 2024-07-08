using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using DIALOGUE;

namespace TESTING
{


    public class testingarch : MonoBehaviour
    {
        DialogueSystem ds;
        TextArchitect architect;

        string[] lines = new string[5]
        {
            "ds = DialogueSystem.instance;ds = DialogueSystem.instance;ds = DialogueSystem.instance;ds = DialogueSystem.instance;ds = DialogueSystem.instance;",
            "architect = new TextArchitect(ds.dialogueContainer.dialogueText)architect = new TextArchitect(ds.dialogueContainer.dialogueText)",
            "Mlse if (Input.GetKeyDown(KeyCode.A))lse if (Input.GetKeyDown(KeyCode.A))",
            "architect.Append(lines[Random.Range(0, lines.Length)]);architect.Append(lines[Random.Range(0, lines.Length)]);：",
            "f (Input.GetKeyDown(KeyCode.Space))f (Input.GetKeyDown(KeyCode.Space))",

        };
        // Start is called before the first frame update
        void Start()
        {
            ds = DialogueSystem.instance;
            architect = new TextArchitect(ds.dialogueContainer.dialogueText);
            architect.buildmethod = TextArchitect.Buildmethod.fade;
        }

        // Update is called once per frame
        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Space))
            {
                if (architect.isBuilding)
                {
                    if (!architect.hurryUp)
                    {
                        architect.hurryUp = true;
                    }
                    else
                    {
                        architect.ForceComplete();
                    }
                }else
                architect.Build(lines[Random.Range(0, lines.Length)]);
            }
            else if (Input.GetKeyDown(KeyCode.A))
            {
                architect.Append(lines[Random.Range(0, lines.Length)]);
            }
        
        }
    }
}
