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
            "11111124141421414141244141414211111124141421414141244141414211111241414214141412441414142111111241414214141412441414142",
            "211111124141421414141244141411111112414142141414124414111112414142141414124414141421111112414142141414124414141421414242",
            "311111124141421414141244141411111112414142141414124414111112414142141414124414141421111112414142141414124414141421414242",
            "411111124141421414141244141411111124141421414141244141111112414142141414124414141421111112414142141414124414141424142142",
            "511111124141421414141244141111111241414214141412441414111112414142141414124414141421111112414142141414124414141421424142",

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
