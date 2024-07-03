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
            "111111241414214141412441414142",
            "2111111241414214141412441414142",
            "3111111241414214141412441414142",
            "4111111241414214141412441414142",
            "5111111241414214141412441414142",

        };
        // Start is called before the first frame update
        void Start()
        {
            ds = DialogueSystem.instance;
            architect = new TextArchitect(ds.dialogueContainer.dialogueText);
            architect.buildmethod = TextArchitect.Buildmethod.typewriter;
        }

        // Update is called once per frame
        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Space))
            {
                architect.Build(lines[Random.Range(0, lines.Length)]);
            }
            else if (Input.GetKeyDown(KeyCode.A))
            {
                architect.Append(lines[Random.Range(0, lines.Length)]);
            }
        
        }
    }
}
