using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System;

namespace COMMANDS
{
    public class CommandDatabase
    {
        private Dictionary<string, Delegate> database = new Dictionary<string, Delegate>();

        internal readonly List<(string Key, string Name, Delegate Handler, CommandLayout Layout)> Registrations = new();
        internal readonly Dictionary<string, CommandDatabase> Scopes;

        public CommandDatabase() : this(new Dictionary<string, CommandDatabase>()) { }
        internal CommandDatabase(Dictionary<string, CommandDatabase> scopes) => Scopes = scopes;

        internal CommandDatabase CreateScope(string name)
        {
            name = name.ToLower();
            if (Scopes.TryGetValue(name, out var existing))
            {
                Debug.LogWarning($"a database by the name of '{name}' is already exist");
                return existing;
            }
            var child = new CommandDatabase();
            Scopes.Add(name, child);
            return child;
        }

        public bool HasCommand(string commandName) => database.ContainsKey(commandName.ToLower());

        public void AddCommand(string commandName, Delegate command) => AddCommand(commandName, command, null);

        internal void AddCommand(string commandName, Delegate command, CommandLayout layout)
        {
            string spelling = commandName;
            commandName = commandName.ToLower();

            if (!database.ContainsKey(commandName))
            {
                database.Add(commandName, command);
                Registrations.Add((commandName, spelling, command, layout));
            }
            else
            {
                Debug.LogError($"command already exists in the database '{commandName}'");
            }
        }

        public Delegate GetCommand(string commandName)
        {
            commandName = commandName.ToLower();
            if (!database.ContainsKey(commandName))
            {
                Debug.LogError($"command  '{commandName}' does not exist in the database");
                return null;
            }
            else
            {
                return database[commandName];
            }
        }
    }
}
