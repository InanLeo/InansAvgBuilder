using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using DIALOGUE;

namespace TESTING
{


    public class TestingParaser : MonoBehaviour
    {
        // Start is called before the first frame update
        void Start()
        {
            string line = "Speaker \"Dialogue \\\"goes\\\" here\" Command(arguement here)";

            DialogueParser.Parse(line);
        }

        // Update is called once per frame
        void Update()
        {

        }
    }
}
