using COMMANDS;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEngine;

namespace COMMANDS
{


    public class CMD_DatabaseExtension_Shader : CMD_DatabaseExtension
    {
        // Start is called before the first frame update
        private static string[] PARAM_ENABLE => new string[] { "-e", "-enabled" };
        new public static void Extend(CommandDatabase datebase)
        {
            //variable assignment
            datebase.AddCommand("ToggleCRT", new Action<string[]>(ToggleCRT));
        }

        private static void ToggleCRT(string[] data)
        {
            bool enable = false;
            var parameters = ConvertDataToParameters(data);
            parameters.TryGetValue(new string[] { "-e", "-enabled" }, out enable, defaultValue: true);

            if (enable == false)
            {
                MaterialSwitchController.instance.SetCRTInactive();
            }

            if (enable == true)
            {
                MaterialSwitchController.instance.SetCRTActive();
            }
        }
        
    }
}