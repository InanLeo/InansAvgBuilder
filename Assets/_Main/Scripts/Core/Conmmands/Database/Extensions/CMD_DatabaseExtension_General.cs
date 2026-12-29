using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System;
using DIALOGUE;
using DG.Tweening;
using UnityEngine.Localization.Settings;

using static COMMANDS.CommandLayout;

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
            database.AddCommand("wait", new Func<string, IEnumerator>(Wait),
                new CommandLayout(StopEffect.NoCallback, TargetKind.None, 0, 1,
                    Direct("time", 0f, unit: "scaled seconds")));

            database.AddCommand("showdb", new Func<IEnumerator>(ShowDialogueBox));
            database.AddCommand("hidedb", new Func<IEnumerator>(HideDialogueBox));

            database.AddCommand("showui", new Func<string[],IEnumerator>(ShowDialogueSystem),
                new CommandLayout(StopEffect.NoCallback, TargetKind.None, 0, 0,
                    Arg("speed", PARAM_SPEED, 1f),
                    Arg("immediate", PARAM_IMMEDIATE, false)));
            database.AddCommand("hideui", new Func<string[],IEnumerator>(HideDialogueSystem),
                new CommandLayout(StopEffect.NoCallback, TargetKind.None, 0, 0,
                    Arg("speed", PARAM_SPEED, 1f),
                    Arg("immediate", PARAM_IMMEDIATE, false)));

            database.AddCommand("load", new Action<string[]>(LoadNewDialogueFile),
                new CommandLayout(StopEffect.NoCallback, TargetKind.None, 0, 0,
                    Arg<string>("file", PARAM_FILEPATH, null),
                    Arg("enqueue", PARAM_ENQUEUE, false)));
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
            // Chapter cleanup owns only the actor transitions, never menu, chapter or audio tweens.
            DOTween.Complete(CHARACTERS.Character.ChapterTween);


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

#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
            if (VISUALNOVEL.VNManager.Session.ActiveChapter is StoryRunner runner)
            {
                var id = CommandManager.instance.ExecutingId;
                if (file == null) throw new InvalidOperationException($"找不到章节资源 {filePath}。");
                if (LocalizationSettings.SelectedLocale.Identifier.Code == "en" &&
                    Resources.Load<TextAsset>(filePath + "_eng") == null)
                    throw new InvalidOperationException($"找不到章节资源 {filePath}_eng。");
                var target = FileManager.ReadConversation(file, filePath);
                if (target.Origin == null || !runner.RequestLoad(id, target, enqueue))
                    throw new InvalidOperationException($"章节请求已失效或来源不明 {filePath}。");
                return;
            }
#endif
            if (file == null)
            {
                Debug.LogWarning($"counld not find file '{filePath}'");
                return;
            }

            Conversation newConversation = FileManager.ReadConversation(file, filePath);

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
