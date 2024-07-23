using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using COMMANDS;

public class CMDTesting : MonoBehaviour
{
    // Start is called before the first frame update
    void Start()
    {
        //StartCoroutine(Running());

    }

    // Update is called once per frame
    void Update()
    {
        
    }

    IEnumerator Running()
    {
        yield return CommandManager.instance.Execute("print");
        yield return CommandManager.instance.Execute("print_1p", "hello world");
        yield return CommandManager.instance.Execute("print_mp", "1", "2", "lin312323e3");

        yield return CommandManager.instance.Execute("lambda");
        yield return CommandManager.instance.Execute("lambda_1p", "hello wor3ld");
        yield return CommandManager.instance.Execute("lambda_mp", "line1", "line2", "line33");

        yield return CommandManager.instance.Execute("process");
        yield return CommandManager.instance.Execute("process_1p", "4");
        yield return CommandManager.instance.Execute("process_mp", "processline1", "processline2", "processline33");
    }
}
