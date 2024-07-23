using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System;
using COMMANDS;

namespace TESTING
{

    public class CMD_DatabaseExtension_Examples : CMD_DatabaseExtension
    {
        new public static void Extend(CommandDatabase database)
        {
            //add command with no parameters
            database.AddCommand("print", new Action(PrintDefaultMessage));
            database.AddCommand("print_1p", new Action<string>(PrintUserMessage));
            database.AddCommand("print_mp", new Action<string[]>(PrintLines));

            //add lambda tieh no parameters

            database.AddCommand("lambda", new Action(() => { Debug.Log("Printing a default message to console from lambda command"); }));
            database.AddCommand("lambda_1p", new Action<string>((arg) => { Debug.Log($"Log user Lambda Message: '{arg}'"); }));
            database.AddCommand("lambda_mp", new Action<string[]>((args) => { Debug.Log(string.Join(", ", args)); }));

            //add coroutine with no parameters

            database.AddCommand("process", new Func<IEnumerator>(Simpleprocess));
            database.AddCommand("process_1p", new Func<string, IEnumerator>(Lineprocess));
            database.AddCommand("process_mp", new Func<string[], IEnumerator>(Linesprocess));

        }

        private static void PrintDefaultMessage()
        {
            Debug.Log("Printing a default message to console");
        }

        private static void PrintUserMessage(string message)
        {
            Debug.Log($"User Message: '{message}'");
        }

        private static void PrintLines(string[] lines)
        {
            int i = 1;
            foreach (string line in lines)
            {
                Debug.Log($"{i++}. '{line}'");
            }
        }

        private static IEnumerator Simpleprocess()
        {
            for (int i = 0; i <= 5; i++)
            {
                Debug.Log($"process ruingning... [{i}]");
                yield return new WaitForSeconds(1);
            }
        }

        private static IEnumerator Lineprocess(string data)
        {
            if (int.TryParse(data, out int num))
                for (int i = 0; i <= num; i++)
                {
                    Debug.Log($"process ruingning... [{i}]");
                    yield return new WaitForSeconds(1);
                }
        }

        private static IEnumerator Linesprocess(string[] data)
        {
            foreach (string line in data)
            {
                Debug.Log($"process message: '{line}'");
                yield return new WaitForSeconds(2);
            }
        }
    }
}
