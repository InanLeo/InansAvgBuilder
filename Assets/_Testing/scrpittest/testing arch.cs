using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace TESTING
{


    public class testingarch : MonoBehaviour
    {
        DialogueSystem ds;
        TextArchitect architect;

        string[] lines = new string[5]
        {
            "1",
            "2",
            "3",
            "4",
            "5",

        };
        // Start is called before the first frame update
        void Start()
        {
            ds = DialogueSystem.instance;
            architect = new TextArchitect(ds.dialogueContainer.dialogueText);
            architect.buildmethod = TextArchitect.Buildmethod.instant;
        }

        // Update is called once per frame
        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Space))
                architect.Build(lines[Random.Range(0, lines.Length)]);
        }
    }
}
