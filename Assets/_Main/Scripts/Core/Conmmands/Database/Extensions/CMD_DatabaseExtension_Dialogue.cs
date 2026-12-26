using DIALOGUE;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

using static COMMANDS.CommandLayout;

namespace COMMANDS
{
    public class CMD_DatabaseExtension_Dialogue : CMD_DatabaseExtension
    {
        private static string[] PARAM_ENABLE => new string[] { "-e", "-enabled" };
        private static string[] PARAM_IMMEDIATE => new string[] { "-i", "-immediate" };
        private static string[] PARAM_SPEED => new string[] { "-spd", "-speed" };
        private static string[] PARAM_SMOOTH => new string[] { "-sm", "-smooth" };

        private static string[] PARAM_ALIGNMENT => new string[] { "-a", "-alignment" };
        private static string[] PARAM_FONTSTYLE => new string[] { "-fs", "-fontstyle" };

        private static string[] PARAM_OPTIONS => new string[] { "-o", "-options" };
        private static string[] PARAM_NUMBER => new string[] { "-n", "-number" };

        new public static void Extend(CommandDatabase database)
        {


            database.AddCommand("setFontStyle", new Action<string[]>(SetFontStyle),
                new CommandLayout(StopEffect.NoCallback, TargetKind.None, 0, 0,
                    Arg("fontStyle", PARAM_FONTSTYLE, 5, range: "1 Bold, 2 Italic, 3 Underline, 4 Strikethrough, otherwise Normal")));


            database.AddCommand("setAlignment", new Action<string[]>(SetAlignment),
                new CommandLayout(StopEffect.NoCallback, TargetKind.None, 0, 0,
                    Arg("alignment", PARAM_ALIGNMENT, 5, range: "1 Center, 2 MidlineJustified, otherwise TopLeft")));

            database.AddCommand("setspacingoptions", new Action<string[]>(SetSpacingOptions),
                new CommandLayout(StopEffect.NoCallback, TargetKind.None, 0, 0,
                    Arg<string>("option", PARAM_OPTIONS, null, range: "character | word | line | paragraph"),
                    Arg("number", PARAM_NUMBER, 0f)));
        }

        public static void SetAlignment(string[] data)
        {
            int AlighmentMode;

            var parameters = ConvertDataToParameters(data);

            parameters.TryGetValue(PARAM_ALIGNMENT, out AlighmentMode, defaultValue: 5);

            DialogueSystem.instance.SetAlignment(AlighmentMode);

        }

        public static void SetFontStyle(string[] data)
        {
            int fontStyle;

            var parameters = ConvertDataToParameters(data);

            parameters.TryGetValue(PARAM_FONTSTYLE, out fontStyle, defaultValue: 5);

            DialogueSystem.instance.SetFontStyle(fontStyle);

        }

        public static void SetSpacingOptions(string[] data)
        {
            string option;
            float number;

            var parameters = ConvertDataToParameters(data);
            parameters.TryGetValue(PARAM_OPTIONS, out option);
            parameters.TryGetValue(PARAM_NUMBER, out number, defaultValue: 0);

            DialogueSystem.instance.SetSpacingOptions(option,number);
        }

    }
}