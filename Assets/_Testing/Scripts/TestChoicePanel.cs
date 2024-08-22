using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class TestChoicePanel : MonoBehaviour
{
    ChoicePanel panel;
    // Start is called before the first frame update
    void Start()
    {
        panel = ChoicePanel.instance;

        StartCoroutine(Running());
    }

    // Update is called once per frame
    void Update()
    {
        
    }
    IEnumerator Running()
    {
        string[] choices = new string[]
        {
            "1",
            "2",
            "3",
            "4wqewqeqwrqwrwqeqwrqwrwqeqwrqwrwqeqwrqwrwqeqwrqwrwqeqwrqwr",
        };

        panel.Show("what is the number?", choices);

        while(panel.isWaitingOnUserChoice)
            yield return null;

        var desicion = panel.lastDecision;

        Debug.Log($"made choice {desicion.answerIndex}'{desicion.choices[desicion.answerIndex]}");

    }
}
