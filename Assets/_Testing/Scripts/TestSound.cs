using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using DIALOGUE;

public class TestSound : MonoBehaviour
{

    // Start is called before the first frame update
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        if (Input.GetKeyDown(KeyCode.E))
        {
            DialogueSystem.instance.Show();
        }

        if (Input.GetKeyDown(KeyCode.R))
        {
            DialogueSystem.instance.Hide();
        }
    }
}
