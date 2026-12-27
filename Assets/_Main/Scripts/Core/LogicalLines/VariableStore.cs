using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class VariableStore
{
    internal const string DEFAULT_DATABASE_NAME = "Default";
    public const char DATABASE_VARIABEL_RELATIONAL_ID = '.';
    public static readonly string REGEX_VARIABLE_IDS = @"[!]?\$[a-zA-Z0-9_.]+";
    public const char VARIABLE_ID = '$';
    
    public class Database
    {
        public Database(string name)
        {
            this.name = name;
            Variables = new Dictionary<string, Variable>();
        }
        public string name;
        public Dictionary<string, Variable> Variables = new Dictionary<string, Variable>();
    }

    public abstract class Variable
    {
        public abstract object Get();
        public abstract void Set(object value);
    }

    public class Variable<T> : Variable
    {
        private T value;

        private Func<T> getter;
        private Action<T> setter;

        public Variable(T defaultValue = default, Func<T> getter = null, Action<T> setter = null)
        {
            value = defaultValue;

            if (getter == null)
            {
                this.getter = () => value;
            }
            else
            {
                this.getter = getter;
            }

            if (setter == null)
            {
                this.setter = newValue => value = newValue;
            }
            else
            {
                this.setter = setter;
            }
        }

        public override object Get() => getter();


        public override void Set(object newValue)
        {
            if (newValue is T)
            {
                setter((T)newValue);
            }
            else
            {
                setter((T)Convert.ChangeType(newValue, typeof(T)));
            }
        }

    }

    public static Dictionary<string, Database> databases => VISUALNOVEL.VNManager.Session.Databases;

    internal static Dictionary<string, Database> CreateDatabases()
    {
        return new Dictionary<string, Database> { { DEFAULT_DATABASE_NAME, new Database(DEFAULT_DATABASE_NAME) } };
    }

    private static Database defaultDatabase => databases[DEFAULT_DATABASE_NAME];
    public static bool CreateDatabase(string name)
    {
        if (!databases.ContainsKey(name))
        {
            databases[name] = new Database(name);
            return true;
        }

        return false;
    }

    public static Database GetDatabase(string name)
    {
        if (name == String.Empty)
        {
            return defaultDatabase;
        }

        if (!databases.ContainsKey((name)))
        {
            CreateDatabase(name);
        }

        return databases[name];
    }

    public static bool CreateVariable<T>(string name, T defaultValue, Func<T> getter = null, Action<T> setter = null)
    {
        (string[] parts, Database db, string variableName) = ExtractInfo(name);
        

        if (db.Variables.ContainsKey(variableName))
        {
            return false;
        }

        db.Variables[variableName] = new Variable<T>(defaultValue, getter, setter);
        return true;
    }

    public static bool TryGetValue(string name, out object variable)
    {
        (string[] parts, Database db, string variableName) = ExtractInfo(name);

        if (!db.Variables.ContainsKey(variableName))
        {
            variable = null;
            return false;
        }

        variable = db.Variables[variableName].Get();
        return true;
    }

    public static bool TrySetValue<T>(string name, T value)
    {
        (string[] parts, Database db, string variableName) = ExtractInfo(name);

        if (!db.Variables.ContainsKey(variableName))
        {
            return false;
        }

        db.Variables[variableName].Set(value);
        return true;
    }

    public static void RemoveVariable(string name)
    {
        (string[] parts, Database db, string variableName) = ExtractInfo(name);

        if (db.Variables.ContainsKey(variableName))
        {
            db.Variables.Remove(variableName);
        }
    }
    public static void RemoveAllVariables()
    {
        databases.Clear();
        databases[DEFAULT_DATABASE_NAME] = new Database(DEFAULT_DATABASE_NAME);
    }

    public static bool HasVariable(string name)
    {
        string[] parts = name.Split(DATABASE_VARIABEL_RELATIONAL_ID);
        Database db = parts.Length > 1 ? GetDatabase(parts[0]) : defaultDatabase;
        string VariableName = parts.Length > 1 ? parts[1] : parts[0];

        return db.Variables.ContainsKey(VariableName);
    }
    private static (string[], Database, string) ExtractInfo(string name)
    {
        string[] parts = name.Split(DATABASE_VARIABEL_RELATIONAL_ID);
        Database db = parts.Length>1? GetDatabase(parts[0]): defaultDatabase;
        string VariableName = parts.Length > 1 ? parts[1] : parts[0];

        return (parts, db, VariableName);
    }

    
    public static void PrintAllDatabases()
    {
        foreach (KeyValuePair<string, Database> dbEntry in databases)
        {
            Debug.Log($"Database: '{dbEntry.Key}'");
        }
    }

    public static void PrintAllVariables(Database database = null)
    {
        if (database != null)
        {
            PrintAllDatabaseVariables(database);
            return;
        }

        foreach (var dbEntry in databases)
        {
            PrintAllDatabaseVariables(dbEntry.Value);
        }
    }

    
    public static void PrintAllDatabaseVariables(Database database)
    {
        foreach (KeyValuePair<string, Variable> variablePair in database.Variables)
        {
            string variableName = variablePair.Key;
            object variableValue = variablePair.Value.Get();
            Debug.Log($"Database : {database.name}, Variable name : {variableName}, variable value : {variableValue}");
        }
    }
}
