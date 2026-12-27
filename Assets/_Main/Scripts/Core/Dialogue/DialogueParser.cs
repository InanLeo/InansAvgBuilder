using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace DIALOGUE
{

    

    public class DialogueParser
    {

        private const string commandRegexPattern = "[\\w\\[\\]]*[^\\s]\\(";


        public static DialogueLine Parse(string rawLine)
        {
            //Debug.Log($"Parsing line - '{rawLine}'");

            (string speaker, string dialogues, string commands) = RipConent(rawLine);

            //Debug.Log($"speaker = '{speaker}' /n dialogue = '{dialogues}' /n commands = '{commands}')");

            commands = TagManager.Inject(commands);

            return new DialogueLine(rawLine,speaker, dialogues, commands);

            
        }


        // Raw pre-injection suffix for tools. Do not evaluate session variables during inspection.
        internal static string CommandSource(string line) => RipConent(line).Item3;

        internal static (string,string,string) RipConent(string rawLine)
        {
            string speaker = "", dialogues = "", commands = " ";

            int dialogueStart = -1;
            int dialogueEnd = -1;
            bool isEscaped = false;

            for (int i = 0; i< rawLine.Length; i++)
            {
                char current = rawLine[i];
                if (current == '\\')
                {
                    isEscaped = true;
                }
                else if (current == '"' && !isEscaped)
                {
                    if (dialogueStart == -1)
                        dialogueStart = i;
                    else if (dialogueEnd == -1)
                        dialogueEnd = i;
                    
                }
                else
                    isEscaped = false;
            }

            // Debug.Log(rawLine.Substring(dialogueStart + 1, (dialogueEnd - dialogueStart)-1 ));

            //Identify commad pattern
            Regex commandRegex = new Regex(commandRegexPattern);
            MatchCollection matches = commandRegex.Matches(rawLine);
            int commandStart = -1;

            foreach(Match match in matches)
            {
                if (match.Index < dialogueStart || match.Index > dialogueEnd)
                {
                    commandStart = match.Index;
                    break;
                }
           
            }

            if(commandStart != -1 && (dialogueStart == -1 && dialogueEnd == -1))
            {
                return ("", "", rawLine.Trim()); 
            }
            

            if(dialogueStart != -1 && dialogueEnd != -1 && (commandStart == -1 || commandStart > dialogueEnd))
            {
                //we know we have a dialogue line
                speaker = rawLine.Substring(0, dialogueStart).Trim();
                dialogues = rawLine.Substring(dialogueStart + 1, dialogueEnd - dialogueStart - 1).Replace("\\\"", "\"");
                if(commandStart != -1)
                {
                    commands = rawLine.Substring(commandStart).Trim();
                }

            }else if (commandStart != -1 && dialogueStart > commandStart)
            {
                commands = rawLine;
            }
            else
            {
                dialogues = rawLine;
            }

            

            return (speaker, dialogues, commands);
        }

    }
}
