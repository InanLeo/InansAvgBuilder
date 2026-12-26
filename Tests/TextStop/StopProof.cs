#if UNITY_EDITOR
// Only in an isolated copy, in Assets root. No substitution of story or media.
using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEditor;
using UnityEditor.SceneManagement;
using DIALOGUE;
using VISUALNOVEL;
using Object=UnityEngine.Object;

[InitializeOnLoad]
public static class StopProof
{
    const string Key="Cinema.StopProof";
    static bool Flag(string name)=>Environment.GetCommandLineArgs().Contains(name);
    static int last,errors,homes;
    static string label;
    static readonly Stack<IEnumerator> work=new();
    static void Log(string s)=>Debug.Log("STOP "+label+" "+s);
    static void Check(bool ok,string detail){if(!ok)throw new InvalidDataException(label+" "+detail);}
    static StopProof()=>EditorApplication.update+=Tick;
    static void Observe(string message,string stack,LogType type)
    {
        if(type!=LogType.Error && type!=LogType.Exception && type!=LogType.Assert)return;
        errors++;
    }
    static void Guard()
    {
        Check(Application.isBatchMode && Flag("-noaudio") && !Directory.Exists(".git") && !File.Exists(".git") &&
          Application.companyName=="P0Isolation" && Application.productName=="GoldfishP6aMedia661" &&
          Application.persistentDataPath.EndsWith("/P0Isolation/GoldfishP6aMedia661") &&
          Path.GetFullPath(FilePaths.gameSaves).Replace('\\','/')==Application.dataPath+"/Appdata/Save Files/" &&
          (!Directory.Exists(FilePaths.gameSaves) || !Directory.EnumerateFiles(FilePaths.gameSaves).Any(x=>!x.EndsWith(".meta"))) &&
          FilePaths.root==Application.dataPath+"/gameData/","disposable only");
        Directory.CreateDirectory(FilePaths.gameSaves);
    }
    public static void Begin()
    {
        Guard();
        EditorSceneManager.OpenScene("Assets/Scenes/Main Menu.unity");
        SessionState.SetFloat(Key,(float)EditorApplication.timeSinceStartup+320);
        EditorApplication.EnterPlaymode();
    }
    static void Tick()
    {
        var end=SessionState.GetFloat(Key,0);
        if(end==0)return;
        int code=0;
        try
        {
            if(EditorApplication.timeSinceStartup>end)throw new TimeoutException(label);
            if(!EditorApplication.isPlaying || last==Time.frameCount || Time.frameCount<10)return;
            last=Time.frameCount;
            if(work.Count==0)work.Push(Run());
            while(work.Count>0)
            {
                var cursor=work.Peek();
                if(!cursor.MoveNext()){work.Pop();continue;}
                if(cursor.Current is IEnumerator nested)work.Push(nested);
                else return;
            }
        }
        catch(Exception e){Debug.LogException(e);code=2;}
        SessionState.EraseFloat(Key);
        Application.logMessageReceived-=Observe;
        Log($"exit={code} errors={errors} homes={homes}");
        EditorApplication.Exit(code);
    }

    static int ticks;
    static IEnumerator Sentinel()
    {
        while(true){ticks++;yield return null;}
    }

    // A private UI host exercises Stop independently of the live story presenter.
    static IEnumerator Isolated(TextArchitect live)
    {
        var go=new GameObject("StopProof",typeof(RectTransform),typeof(CanvasRenderer),typeof(TMPro.TextMeshProUGUI));
        go.transform.SetParent(live.tmpro.transform.parent,false);
        var ui=go.GetComponent<TMPro.TextMeshProUGUI>();
        ui.font=live.tmpro.font;
        ui.raycastTarget=false;
        var text=new TextArchitect(ui);
        string line=live.currentText;
        Check(line.Length>5,"sample");
        ui.StartCoroutine(Sentinel());
        int start=ticks;
        var first=text.Build(line+line);
        Check(text.OwnsBuild(first),"fresh build");
        text.Stop();
        int frozen=ui.maxVisibleCharacters;
        text.Stop();
        for(int i=0;i<5;i++)yield return null;
        Check(!text.isBuilding && !text.OwnsBuild(first) && ticks>start && ui.maxVisibleCharacters==frozen,
              "only owned coroutine stops");
        var second=text.Build(line);
        Check(!text.OwnsBuild(first) && text.OwnsBuild(second),"replacement");
        while(text.isBuilding)yield return null;
        Check(text.currentText==line && ui.maxVisibleCharacters>=ui.textInfo.characterCount,"natural completion");
        var append=text.Append(line);
        Check(text.OwnsBuild(append),"append");
        text.ForceComplete();
        Check(text.currentText==line+line && !text.isBuilding && !text.OwnsBuild(append) &&
              ui.maxVisibleCharacters>=ui.textInfo.characterCount,"forced completion");
        var stale=text.Build(line+line);
        Object.Destroy(go);
        yield return null;
        yield return null;
        Check(!ui && !ReferenceEquals(ui,null) && ReferenceEquals(text.tmpro,null) &&
              text.OwnsBuild(stale),"missing native target");
        text.Stop();
        text.Stop();
        Check(!text.isBuilding && !text.OwnsBuild(stale),"detached handle");
        Log("specificStop=True sentinel=True duplicate=True natural=True append=True force=True nativeGone=True revoked=True");
    }

    static IEnumerator Case(bool english,bool replace)
    {
        label=(english?"en":"zh")+(replace?"Replace":"Confirm");
        while(!MainMenu.instance || !LocalizationSettings.InitializationOperation.IsDone)yield return null;
        string locale=english?"en":"zh-Hans";
        LocalizationSettings.SelectedLocale=LocalizationSettings.AvailableLocales.Locales.Single(l=>l.Identifier.Code==locale);
        while(!LocalizationSettings.InitializationOperation.IsDone)yield return null;
        var runner=VNManager.BeginStageTrial(StoryRunner.StageSample.Video);
        MainMenu.instance.ContinueGame();
        while(runner.PendingStage==null)
        {
            Check(runner.Diagnostic==null,runner.Diagnostic);
            yield return null;
        }
        var op=runner.PendingStage;
        var step=runner.Current;
        var game=DialogueSystem.instance;
        var live=game.conversationManager.architect;
        int line=english?288:291;
        Check(step.Instruction+1==line && runner.Origin.Locale==locale && step.Reason==StoryRunner.Wait.Reveal &&
              op.Target.Speech.Line==line && live.OwnsBuild(op.Reveal),"live source");
        if(replace)
        {
            // Same exact text on the same architect, a new handle. No intervening frame.
            var newer=live.Build(live.fulltargetText);
            Check(!live.OwnsBuild(op.Reveal) && live.OwnsBuild(newer),"handle switch");
            Check(runner.Cancel(step) && runner.Current.Reason==StoryRunner.Wait.Cancelled &&
                  !runner.Cancel(step) && !runner.TryConfirmStage(step,op) &&
                  !runner.AccelerateStage(step,op,Time.frameCount) && live.OwnsBuild(newer),
                  "old operation touched new reveal");
            yield return null;
            Check(live.OwnsBuild(newer) && runner.PendingStage==null,"stale after frame");
            live.Stop();
            Check(!live.OwnsBuild(newer),"release replacement");
            Log($"line={line} oldOwnerRejected=True newHandleSurvived=True");
        }
        else
        {
            while(runner.Current.Reason!=StoryRunner.Wait.Confirm || !game.prormpt.isShowing)
            {
                Check(runner.Diagnostic==null,runner.Diagnostic);
                yield return null;
            }
            var wait=runner.Current;
            string original=live.currentText;
            Check(!live.isBuilding && !live.OwnsBuild(op.Reveal) && wait.Instruction+1==line &&
                runner.ConfirmedStage.Speech.Text==original && runner.PendingMedia==null &&
                runner.PendingStage==null,"normal confirm");
            yield return Isolated(live);
            Check(live.currentText==original && game.prormpt.isShowing && wait==runner.Current &&
                  runner.Origin.Locale==locale && LocalizationSettings.SelectedLocale.Identifier.Code==locale,
                  "unchanged prompt");
            Log($"line={line} wait=Confirm textPreserved=True locale={locale}");
        }
        VNMenuManager.instance.Home();
        while(DialogueSystem.instance || !MainMenu.instance)yield return null;
        for(int i=0;i<5;i++)yield return null;
        Check(VNManager.Session.File==null && VNManager.Session.Trial==null && VNManager.instance==null,
            "Home");
        homes++;
    }

    static IEnumerator Run()
    {
        Guard();
        Application.logMessageReceived+=Observe;
        foreach(bool english in new[]{false,true})
        {
            yield return Case(english,false);
            yield return Case(english,true);
        }
        Guard();
        Check(homes==4 && errors==0,"totals");
    }
}
#endif
