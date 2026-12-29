// Disposable Windows only. Compile with GOLDFISH_READ_QA and a fresh P0Isolation / GoldfishReadQA* identity.
// Include ReadingBindingProbe.cs in the temporary build. Start Read.exe -readQA once per language in an empty profile, then relaunch with -restart.
// Use -english for en and prepare only that player's gameData/vnconfig.cfg. No route trial is enabled.
#if GOLDFISH_READ_QA && !UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.Video;
using CHARACTERS;
using DIALOGUE;
using VISUALNOVEL;

public sealed partial class ReadingColdPlayer : MonoBehaviour
{
    static bool Flag(string flag) => Environment.GetCommandLineArgs().Contains(flag);
    static DialogueSystem Game => DialogueSystem.instance;
    static ConversationManager Story => Game.conversationManager;
    static bool Ready => Game && Story.StableSpeech && Game.prormpt.isShowing;
    static string Text => Story.architect.currentText;
    static string Locale => Flag("-english") ? "en" : "zh-Hans";
    static int Slot => Flag("-english") ? 96 : 99;
    static string Record(int slot) => FilePaths.gameSaves + slot + ".vns";
    const string Video = "Graphics/BG Videos/ShotVedio01";
    const string Rain = "aud_545e8e2e98da4493998d88d4284227ab";
    static GraphicLayer Layer => GraphicPanelManager.instance.GetPanel("Cinematic").GetLayer(0, true);
    int checks;
    string step = "start";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Enter()
    {
        AudioListener.volume = 0;
        if (Application.companyName != "P0Isolation" || !Application.productName.StartsWith("GoldfishReadQA") ||
            !Application.persistentDataPath.Replace('\\', '/').EndsWith("/P0Isolation/" + Application.productName) ||
            !Application.dataPath.EndsWith("/Read_Data") || !Flag("-readQA") || Application.isBatchMode)
        { Application.Quit(31); return; }
        var probe = new GameObject("Isolated reading checks");
        DontDestroyOnLoad(probe);
        Application.runInBackground = true;
        Application.targetFrameRate = 60;
        probe.AddComponent<ReadingColdPlayer>();
    }

    void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
        Debug.Log("READ PASS " + ++checks + " " + message);
    }

    void Update()
    {
        if (Time.realtimeSinceStartup < 80) return;
        Debug.LogError("READ timeout " + step + " " + (Game ? Story.conversationProgress + " " + Text : "menu"));
        Application.Quit(23);
    }

    IEnumerator Start()
    {
        var suite = Flag("-boundary") ? Boundary() : Exercise();
        while (true)
        {
            object wait;
            try
            {
                if (!suite.MoveNext()) break;
                wait = suite.Current;
            }
            catch (Exception error) { Debug.LogException(error); Application.Quit(12); yield break; }
            yield return wait;
        }
        Debug.Log("READ FINISH " + Locale + " restart=" + Flag("-restart") + " passed=" + checks);
        Application.Quit(0);
    }

    void Save(int slot)
    {
        Check(!File.Exists(Record(slot)), "empty slot " + slot);
        var result = VNGameSave.activeFile.TrySave(slot, null);
        Check(result == VNGameSave.SaveResult.Saved, "save " + slot + " result " + result);
        Check(SlotPreview.Read(Record(slot), Path.ChangeExtension(Record(slot), ".jpg")) != null, "preview " + slot);
    }

    static void Next() => Game.OnUserPrompt_next();

    IEnumerator Exercise()
    {
        step = "locale";
        while (!MainMenu.instance || !LocalizationSettings.InitializationOperation.IsDone || Time.frameCount < 20)
            yield return null;
        Check(LocalizationSettings.SelectedLocale.Identifier.Code == Locale, "locale " + Locale);
        bool restart = Flag("-restart");
        int line = Locale == "en" ? 36 : 35;
        string key = "Dialogue Files/Natasha Dream DEMO";
        var original = FileManager.ReadConversation(Resources.Load<TextAsset>(key), key);
        var source = original.GetLines()[line - 1];
        string[] parts = source.Split('"')[1].Split(new[] { "{a}" }, StringSplitOptions.None);
        Check(parts.Length == 3 && original.Origin != null, "imported exact source");
        if (restart)
        {
            int foreign = Slot == 96 ? 99 : 96;
            if (File.Exists(Record(foreign)))
            {
                var before = VNManager.Session;
                Check(VNGameSave.Load(Record(foreign)) == null && VNManager.Session == before, "wrong language refused");
            }
            var previous = VNManager.Session;
            var active = VNGameSave.activeFile;
            VNMenuManager.instance.OpenLoadPage();
            var menu = SaveAndLoadMenu.instance;
            Check(menu.currentPage == (Slot - 1) / menu.slotsPerPage + 1, "recent page over newer unknown branch");
            var bars = menu.GetComponentsInChildren<SaveAndLoadPageNavigationBar>(true);
            Check(bars.Length > 0 && bars.Where(b => b.isActiveAndEnabled).All(b => b.SelectedPage == menu.currentPage),
                "page controls follow Continue");
            var slot = menu.saveSlots.Single(s => s.fileNumber == Slot);
            var location = slot.PreviewImage.transform.Find("Continue/Location")?.GetComponent<TMPro.TMP_Text>();
            Check(location && location.text.Contains(line.ToString()) &&
                location.text.Contains(Locale == "en" ? "Continue" : "\u7ee7\u7eed\u9605\u8bfb") &&
                slot.PreviewImage.texture != menu.emptyFileImage, "localized Continue with validated preview");
            var button = menu.saveSlots.Single(s => s.fileNumber == Slot).loadButton;
            step = "menu load";
            while (!button.isActiveAndEnabled || !button.IsInteractable()) yield return null;
            yield return new WaitForSecondsRealtime(.5f);
            location.ForceMeshUpdate();
            Check(location.isActiveAndEnabled && !location.isTextOverflowing && location.textInfo.lineCount == 1,
                "Continue fits preview");
            Check(location.text == (Locale == "en" ? "Continue \u00b7 Natasha \u00b7 Line 36, part 2" :
                "\u7ee7\u7eed\u9605\u8bfb \u00b7 \u5a1c\u5854\u838e \u00b7 \u7b2c35\u884c\u7b2c2\u6bb5") &&
                VNManager.Session == previous && VNGameSave.activeFile == active, "exact label, browse only");
            button.onClick.Invoke();
            Check(VNManager.Session == previous && VNGameSave.activeFile == active &&
                VNManager.Session.MenuLoad?.slotNumber == Slot, "explicit slot staged");
        }
        else MainMenu.instance.ClickStartNewGame();
        step = "game";
        while (!Ready) yield return null;
        Game.SendMessage("OnApplicationFocus", true);
        yield return null;
        foreach (var go in Game.gameObject.scene.GetRootGameObjects())
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                if (t.GetComponents<Component>().Any(c => !c))
                    Debug.Log("READ missing component " + t.parent?.name + "/" + t.name);
        if (!restart)
        {
            Check(Story.CurrentSegment?.Line == 3, "Yuri first wait");
            original.SetProgress(line - 1);
            Game.Say(original);
            step = "first part";
            while (!Ready || Story.CurrentSegment?.Segment != 1) yield return null;
            Next();
            step = "second part";
            while (!Ready || Story.CurrentSegment?.Segment != 2) yield return null;
            while (!VNGameSave.activeFile.StablePoint()) yield return null;
            SeedRetry();
            VariableStore.CreateVariable("Probe.code", "007");
            VariableStore.CreateVariable("Probe.count", 42d);
            var hidden = CharacterManager.instance.CreateCharacter("HondaL");
            hidden.SetPosition(new Vector2(.35f,.45f));
            hidden.SetScale(Vector3.one * .8f);
            hidden.isVisable = false;
            var honda = (Character_Sprite)hidden;
            honda.SetSprite(honda.GetSprite("Honda30_face_03"), 2);
            MemoryController.instance.OpenRoot();
            var cue = new BankCue { sound = Rain, kind = BankKind.Ambience };
            BankAudioPlayer.Dispatch(cue.Argument());
            Layer.SetVideo(Resources.Load<VideoClip>(Video), useAudio:false, filePath:Video, immediate:true);
        }
        step = "stable stage";
        while (!VNGameSave.activeFile.StablePoint()) yield return null;
        Check(Story.CurrentSegment?.Line == line && Story.CurrentSegment?.Segment == 2 && Story.VisiblePart == 2 &&
            Story.conversation.Origin.Version == original.Origin.Version && !Game.autoReader.isOn,
            "source, segment and mode");
        Check(Text == parts[0] + parts[1], "exact second segment");
        Check(VariableStore.TryGetValue("Probe.code", out object code) && code.Equals("007") &&
            VariableStore.TryGetValue("Probe.count", out object count) && count.Equals(42d), "typed values");
        var actor = CharacterManager.instance.GetCharacter("HondaL");
        Check(actor != null && !actor.isVisable && actor.root.localScale == Vector3.one * .8f &&
            actor.targetPosition == new Vector2(.35f,.45f), "hidden pose");
        var spriteActor = (Character_Sprite)actor;
        Check(spriteActor.layers[2].renderer.sprite == spriteActor.GetSprite("Honda30_face_03"), "hidden sprite binding");
        Check(MemoryController.instance.StageEnabled && MemoryController.instance.StageReady, "memory active");
        var track = AudioManager.instance.TryGetChannel(0)?.activeTrack;
        Check(track != null && track.isPlaying && track.loop && track.definition?.id == Rain &&
            track.path == "Audio/Ambience/RainyMood" && track.volume == track.volumeCap, "sustained bank audio");
        var graphic = Layer.currentGraphic;
        Check(graphic != null && graphic.isVideo && graphic.graphicPath == Video && graphic.audio.mute &&
            graphic.video.isPrepared, "video restored muted");
        long firstFrame = graphic.video.frame;
        yield return new WaitForSecondsRealtime(.6f);
        Check(graphic.video.frame != firstFrame && graphic.video.isPlaying, "video advances");
        if (!restart)
        {
            var live = VNGameSave.activeFile;
            Check(SaveAndLoadMenu.MAX_FILES == 99 && live.TrySave(0, null) == VNGameSave.SaveResult.Failed &&
                live.TrySave(100, null) == VNGameSave.SaveResult.Failed && !File.Exists(Record(0)) &&
                !File.Exists(Record(100)), "reject slots outside 1..99");
            Save(Slot);
        }
        Next();
        step = "third part";
        while (!Ready || Story.VisiblePart != 3) yield return null;
        Check(Text == string.Concat(parts) && Story.CurrentSegment?.Line == line, "one confirm reaches third segment");
        if (!restart)
        {
            // Both arms contain an inner conditional with a nonzero parent offset.
            string test = Locale == "en" ? "true" : "false";
            Game.Say(new System.Collections.Generic.List<string> {
                "$Probe.score = 1", "if (true)", "{", "if (" + test + ")", "{", "$Probe.score += 10",
                "narrator \"first arm\"", "}", "else", "{", "$Probe.score += 20", "narrator \"second arm\"",
                "}", "narrator \"parent\"", "}", "narrator \"frontier\"", "narrator \"end\"" });
        }
        else Check(VNGameSave.Load(Record(Slot - 1), true) != null, "load nested child");
        step = "nested";
        while (!Ready || !VNGameSave.activeFile.StablePoint()) yield return null;
        bool Score() => VariableStore.TryGetValue("Probe.score", out var amount) &&
            Convert.ToDouble(amount) == (Locale == "en" ? 11 : 21);
        Check(Text == (Locale == "en" ? "first arm" : "second arm") && Score() &&
            Story.GetConversationQueue().Length == 3, "nested child and single increment");
        if (!restart) Save(Slot - 1);
        yield return null;
        Next();
        step = "parent";
        while (!Ready || Text != "parent") yield return null;
        Check(Score() && Story.GetConversationQueue().Length == 2, "one parent return");
        Next();
        step = "frontier";
        while (!Ready || Text != "frontier") yield return null;
        Check(Score() && Story.GetConversationQueue().Length == 1, "one root return");
    }
}
#endif
