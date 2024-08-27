using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static VariableStore;

public class VstoreTesting : MonoBehaviour
{
    public int var_int = 0;
    // Start is called before the first frame update
    void Start()
    {
        VariableStore.CreateDatabase("DB_numbers");
        VariableStore.CreateDatabase("DB_bool");
        VariableStore.CreateDatabase("DB15");
        VariableStore.CreateDatabase("DB17");

        VariableStore.CreateVariable("L_int", var_int,() => var_int, value => var_int = value);
        VariableStore.CreateVariable("DB_numbers.num1", 1);
        VariableStore.CreateVariable("DB_numbers.num5", 5);
        VariableStore.CreateVariable("DB_bool.lightIsOn", true);
        VariableStore.CreateVariable("float1", 7.5);
        VariableStore.CreateVariable("str1", "hello");
        VariableStore.CreateVariable("str2", "world");
        VariableStore.PrintAllDatabases();

        VariableStore.PrintAllVariables();
    }

    // Update is called once per frame
    void Update()
    {
        if (Input.GetKeyDown(KeyCode.A))
        {
            VariableStore.PrintAllVariables();
        }

        if (Input.GetKeyDown(KeyCode.S))
        {
            string variable = "DB_numbers.num1";
            VariableStore.TryGetValue(variable, out object v);
            VariableStore.TrySetValue(variable, (int)v + 5);
        }

        if (Input.GetKeyDown(KeyCode.D))
        {
            VariableStore.TryGetValue("DB_numbers.num1", out object v1);
            VariableStore.TryGetValue("DB_numbers.num5", out object v2);

            Debug.Log($"num1 + num5 = {(int)v1 + (int)v2}");
        }
        if (Input.GetKeyDown(KeyCode.F))
        {
            VariableStore.TryGetValue("L_int", out object linked_interger);
            VariableStore.TrySetValue("L_int", (int)linked_interger + 5);
        }
    }
}
