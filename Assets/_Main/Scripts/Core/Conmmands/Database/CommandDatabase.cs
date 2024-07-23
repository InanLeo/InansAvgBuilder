using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System;

namespace COMMANDS
{
    public class CommandDatabase
    {
        private Dictionary<string, Delegate> database = new Dictionary<string, Delegate>();

        public bool HasCommand(string commandName) => database.ContainsKey(commandName);

        public void AddCommand(string commandName, Delegate command)
        {
            if (!database.ContainsKey(commandName))
            {
                database.Add(commandName, command);
            }
            else
            {
                Debug.Log($"command already exists in the database '{commandName}'");
            }
        }

        public Delegate GetCommand(string CommandName)
        {
            if (!database.ContainsKey(CommandName))
            {
                Debug.Log($"command  '{CommandName}' does not exist in the database");
                return null;
            }
            else
            {
                return database[CommandName];
            }
        }
    }
}
