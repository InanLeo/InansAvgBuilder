using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System;
using DIALOGUE;
using DG.Tweening;
using UnityEngine.Localization.Settings;

namespace COMMANDS
{
    public class CMD_DatabaseExtension_General : CMD_DatabaseExtension
    {
        private static string[] PARAM_SPEED => new string[] { "-spd", "-speed" };
        private static string[] PARAM_IMMEDIATE => new string[] { "-i", "-immediate" };
        private static string[] PARAM_FILEPATH => new string[] { "-f", "-filepath" };
        private static string[] PARAM_ENQUEUE => new string[] { "-e", "-enqueue" };

        private static string[] PARAM_TIME => new string[] { "-T", "-time" };
        new public static void Extend(CommandDatabase database)
        {
            database.AddCommand("wait", new Func<string, IEnumerator>(Wait));

            database.AddCommand("showdb", new Func<IEnumerator>(ShowDialogueBox));
            database.AddCommand("hidedb", new Func<IEnumerator>(HideDialogueBox));

            database.AddCommand("showui", new Func<string[],IEnumerator>(ShowDialogueSystem));
            database.AddCommand("hideui", new Func<string[],IEnumerator>(HideDialogueSystem));

            database.AddCommand("load", new Action<string[]>(LoadNewDialogueFile));
            database.AddCommand("next", new Action(NextLine));
            database.AddCommand("Mainsecene", new Action(ToMainScene));
            database.AddCommand("chapter", new Action(Chapter));

            database.AddCommand("togglememory", new Action(ToggleMemory));
            database.AddCommand("showmemory", new Action(ShowMemory));
            database.AddCommand("hidememory", new Action(HideMemory));

            database.AddCommand("autohighlight", new Action(AutoHighLight));

            database.AddCommand("killdotween", new Action(Killdotween));
        }

        private static void NextLine()
        {
            /*
            float waitTime = 0;

            var parameters = ConvertDataToParameters(data);

            parameters.TryGetValue(PARAM_TIME, out waitTime);

            yield return new WaitForSeconds(waitTime);
            DialogueSystem.instance.OnSystemPrompt_next();
            */

            DialogueSystem.instance.autoReader.Enable_QuickAutoRead();
        }

        private static void Killdotween()
        {
            DOTween.KillAll();


        }

        private static void Chapter()
        {
            WhiteScreenController.Instance.TriggerFade();


        }

        private static void ToggleMemory()
        {
            MemoryController.instance.toggleMemory();


        }

        private static void ToMainScene()
        {
            VNMenuManager.instance.OnDemoFinish();


        }

        private static void ShowMemory()
        {
            MemoryController.instance.OpenRoot();
        }

        private static void HideMemory()
        {
            MemoryController.instance.CloseRoot();
        }

        private static void AutoHighLight()
        {
            CharacterHighlighter.Instance.ToggleHighlight();
        }

        private static void LoadNewDialogueFile(string[] data)
        {
            string fileName = String.Empty;
            string filePath = String.Empty;

            bool enqueue = false;

            var parameters = ConvertDataToParameters(data);

            parameters.TryGetValue(PARAM_FILEPATH, out fileName);
            parameters.TryGetValue(PARAM_ENQUEUE, out enqueue, defaultValue: false);

            filePath = FilePaths.GetPathToResources(FilePaths.resources_dialogueFiles, fileName);


            
            TextAsset file = Resources.Load<TextAsset>(filePath);

            if (file == null)
            {
                Debug.LogWarning($"counld not find file '{filePath}'");
                return;
            }

            List<string> lines = FileManager.ReadTextAsset(file, includeBlankLines: true);
            Conversation newConversation = new Conversation(lines);

            if (enqueue)
            {
                DialogueSystem.instance.conversationManager.Enqueue(newConversation);
            }
            else
            {
                DialogueSystem.instance.conversationManager.StartConversation(newConversation);
            }
        }

        private static IEnumerator ShowDialogueBox()
        {
            yield return DialogueSystem.instance.dialogueContainer.Show();
        }

        private static IEnumerator HideDialogueBox()
        {
            yield return DialogueSystem.instance.dialogueContainer.Hide();
        }

        private static IEnumerator ShowDialogueSystem(string[] data)
        {
            float speed;
            bool immediate;

            var parameters = ConvertDataToParameters(data);
            parameters.TryGetValue(PARAM_SPEED, out speed, defaultValue: 1f);
            parameters.TryGetValue(PARAM_IMMEDIATE, out immediate, defaultValue: false);



            yield return DialogueSystem.instance.Show(speed,immediate);
        }

        private static IEnumerator HideDialogueSystem(string[] data)
        {
            float speed;
            bool immediate;

            var parameters = ConvertDataToParameters(data);
            parameters.TryGetValue(PARAM_SPEED, out speed, defaultValue: 1f);
            parameters.TryGetValue(PARAM_IMMEDIATE, out immediate, defaultValue: false);

            yield return DialogueSystem.instance.Hide(speed,immediate);
        }

        private static IEnumerator Wait(string data)
        {
            if (float.TryParse(data, out float time))
            {
                yield return new WaitForSeconds(time);
            }
        }
    }
}
