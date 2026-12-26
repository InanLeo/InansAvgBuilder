using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

using static COMMANDS.CommandLayout;

namespace COMMANDS
{


    public class CMD_DatabaseExtension_VisualNovel : CMD_DatabaseExtension
    {
        new public static void Extend(CommandDatabase datebase)
        {
            //variable assignment
            datebase.AddCommand("setplayername", new Action<string>(SetPlayerNameVariable),
                new CommandLayout(StopEffect.NoCallback, TargetKind.None, 0, 0,
                    Direct("name", "")));
        }
        private static void SetPlayerNameVariable(string data)
        {
            VISUALNOVEL.VNGameSave.activeFile.playerName = data;
        }
    }

   
}