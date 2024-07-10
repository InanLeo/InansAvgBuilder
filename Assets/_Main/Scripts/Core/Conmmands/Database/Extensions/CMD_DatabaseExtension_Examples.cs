using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System;

public class CMD_DatabaseExtension_Examples : CMD_DatabaseExtension
{
    new public static void Extend(CommandDatabase database)
    {
        //add command with no parameters
        database.AddCommand("print", new Action(PrintDefaultMessage));
        database.AddCommand("print_1p", new Action<string>(PrintUserMessage)); 

        //add lambda tieh no parameters

        //add coroutine with no parameters

    }

    private static void PrintDefaultMessage()
    {
        Debug.Log("Printing a default message to console");
    }

    private static void PrintUserMessage(string message)
    {
        Debug.Log($"User Message: '{message}'");
    }
}
