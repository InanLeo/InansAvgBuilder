using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class TestSound : MonoBehaviour
{

    // Start is called before the first frame update
    void Start()
    {
        AudioManager.instance.PlaySoundEffect("Audio/SFX/thunder_strong_01",loop:true);
    }

    // Update is called once per frame
    void Update()
    {
        if (Input.GetKeyDown(KeyCode.E))
        {
            AudioManager.instance.StopSoundEffect("thunder_strong_01");
        }
    }
}
