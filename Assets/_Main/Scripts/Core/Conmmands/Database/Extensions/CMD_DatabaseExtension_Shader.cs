using CHARACTERS;
using COMMANDS;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEngine;

using static COMMANDS.CommandLayout;

namespace COMMANDS
{


    public class CMD_DatabaseExtension_Shader : CMD_DatabaseExtension
    {
        // Start is called before the first frame update
        private static string[] PARAM_ENABLE => new string[] { "-e", "-enabled" };

        private static string[] PARAM_IMMEDIATE => new string[] { "-i", "-immediate" };

        private static string[] PARAM_SPEED => new string[] { "-spd", "-speed" };
        new public static void Extend(CommandDatabase database)
        {
            //variable assignment
            database.AddCommand("ToggleCRT", new Action<string[]>(ToggleCRT),
                new CommandLayout(StopEffect.NoCallback, TargetKind.None, 0, 0,
                    Arg("enabled", new[] { "-e", "-enabled" }, true)));
            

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