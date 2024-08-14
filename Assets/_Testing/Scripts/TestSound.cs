using System.Collections;
using System.Collections.Generic;
using UnityEngine;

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
            AudioManager.instance.PlayTrack("Audio/Music/Calm", startingVolume: 0.7f);
        }

        if (Input.GetKeyDown(KeyCode.R))
        {
            AudioManager.instance.StopSoundEffect("thunder_strong_01");
        }
    }
}
