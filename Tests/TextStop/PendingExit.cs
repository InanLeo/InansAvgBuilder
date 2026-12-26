#if UNITY_EDITOR
// Only in an isolated copy, in Assets root. No substitution of story or media.
using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using UnityEngine.Localization.Settings;
using UnityEditor;
using UnityEditor.SceneManagement;
using COMMANDS;
using DIALOGUE;
using VISUALNOVEL;
using Object=UnityEngine.Object;

[InitializeOnLoad]
public static class PendingExit
{
    const string Key="Cinema.PendingExit";
    static bool Flag(string name)=>Environment.GetCommandLineArgs().Contains(name);
    static int last,errors,failures,homes;
    static string label;
    static readonly Stack<IEnumerator> work=new();
    static void Log(string s)=>Debug.Log("EXIT "+label+" "+s);
    static void Check(bool ok,string detail){if(!ok)throw new InvalidDataException(label+" "+detail);}
    static PendingExit()=>EditorApplication.update+=Tick;
    static void Observe(string message,string stack,LogType type)
    {
        if(type!=LogType.Error && type!=LogType.Exception && type!=LogType.Assert)return;
        errors++;
        if(stack.Contains("TextArchitect.Stop") && stack.Contains("VNManager.OnDestroy"))
        {
            failures++;
            witness?.Mark("StopException");
        }
    }
    static void Guard()
    {
        Check(Application.isBatchMode && Flag("-noaudio") && !Directory.Exists(".git") && !File.Exists(".git") &&
          Application.companyName=="P0Isolation" && Application.productName=="GoldfishP6aMedia661" &&
          Application.persistentDataPath.EndsWith("/P0Isolation/GoldfishP6aMedia661") &&
          Path.GetFullPath(FilePaths.gameSaves).Replace('\\','/')==Application.dataPath+"/Appdata/Save Files/" &&
          (!Directory.Exists(FilePaths.gameSaves) || !Directory.EnumerateFiles(FilePaths.gameSaves).Any(x=>!x.EndsWith(".meta"))) &&
          FilePaths.root==Application.dataPath+"/gameData/" ,"disposable only");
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
        UnityEngine.SceneManagement.SceneManager.sceneUnloaded-=Unloaded;
        Log($"exit={code} errors={errors} stopErrors={failures} homes={homes}");
        EditorApplication.Exit(code);
    }
    // Managed wrappers are kept only through the scene callback. Unity null and
    // managed null are different questions when teardown is already in progress.
    static Witness witness;
    static readonly List<string> pending=new();
    static int Hash(object value)=>value==null?0:System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value);
    static class Reports
    {
        public static void Flush(){foreach(string entry in pending)Log(entry);pending.Clear();}
    }
    static void Unloaded(UnityEngine.SceneManagement.Scene scene)=>witness?.Mark("sceneUnloaded");
    sealed class Witness
    {
        internal readonly GameSession session=VNManager.Session;
        internal readonly VNManager owner=VNManager.instance;
        internal readonly DialogueSystem dialogue=DialogueSystem.instance;
        internal readonly StoryRunner runner=VNManager.Session.Trial;
        readonly TextArchitect text;
        readonly TMPro.TMP_Text tmp;
        readonly Coroutine reveal;
        readonly string identity;
        internal Witness()
        {
            text=dialogue.conversationManager.architect;
            tmp=text.tmpro;
            reveal=runner.PendingStage?.Reveal;
            identity=$"s={Hash(session)} r={Hash(runner)} v={owner.GetInstanceID()} tmp={tmp.GetInstanceID()}";
            if(!Flag("-withoutTokens"))
            {
                tmp.destroyCancellationToken.Register(()=>Mark("tmpToken"));
                owner.destroyCancellationToken.Register(()=>Mark("managerToken"));
                dialogue.destroyCancellationToken.Register(()=>Mark("dialogueToken"));
            }
        }
        internal void Mark(string phase)
        {
            var live=VNManager.Session;
            pending.Add($"{phase} {identity} liveS={Hash(live)} same={ReferenceEquals(session,live)} file={live.File!=null} trial={ReferenceEquals(live.Trial,runner)} sameManager={ReferenceEquals(owner,VNManager.instance)} managerAlive={owner!=null} dialogueAlive={dialogue!=null} tmpAlive={tmp!=null} tmpClrNull={ReferenceEquals(tmp,null)} getterClrNull={ReferenceEquals(text.tmpro,null)} owns={text.OwnsBuild(reveal)} building={text.isBuilding} pendingStage={runner.PendingStage!=null} media={runner.PendingMedia!=null} step={runner.Current?.Reason}");
        }
    }

    static IEnumerator Round(bool english,int index,bool settle)
    {
        label=(english?"en":"zh")+index;
        while(!MainMenu.instance || !LocalizationSettings.InitializationOperation.IsDone)yield return null;
        LocalizationSettings.SelectedLocale=LocalizationSettings.AvailableLocales.Locales.Single(l=>l.Identifier.Code==(english?"en":"zh-Hans"));
        while(!LocalizationSettings.InitializationOperation.IsDone)yield return null;
        int before=Hash(VNManager.Session);
        StoryRunner runner;
        try{runner=VNManager.BeginStageTrial(StoryRunner.StageSample.Video);}
        catch(InvalidOperationException ex)
        {
            Log($"refused before={before} after={Hash(VNManager.Session)} file={VNManager.Session.File!=null} trial={VNManager.Session.Trial!=null} manager={VNManager.instance!=null} menu={MainMenu.instance!=null} reason={ex.Message}");
            throw;
        }
        Log($"accepted before={before} after={Hash(VNManager.Session)} runner={Hash(runner)}");
        MainMenu.instance.ContinueGame();
        while(runner.PendingMedia==null)
        {
            Check(runner.Diagnostic==null,runner.Diagnostic);
            yield return null;
        }
        Check(runner.Current==runner.PendingMedia.Owner && runner.Current.Instruction==(english?287:290) &&
            runner.Current.Reason==StoryRunner.Wait.Reveal && runner.PendingStage!=null &&
            runner.PendingMedia.Visual.Created.Single(g=>g.Graphic.isVideo).Player.clip.name=="ShotVedio01","source");
        if(settle)
        {
            while(runner.Current.Reason!=StoryRunner.Wait.Confirm)
            {
                Check(runner.Diagnostic==null,runner.Diagnostic);
                yield return null;
            }
        }
        else Check(!runner.MediaReady && runner.ConfirmedStage==null,"missed preparation");
        witness=new Witness();
        witness.Mark(settle?"confirmedHome":"pendingHome");
        VNMenuManager.instance.Home();
        while(DialogueSystem.instance || !MainMenu.instance)yield return null;
        for(int i=0;i<6;i++)yield return null;
        witness.Mark("menu");
        Reports.Flush();
        homes++;
        bool clean=!ReferenceEquals(witness.session,VNManager.Session) && VNManager.Session.File==null &&
            VNManager.Session.Trial==null && VNManager.instance==null && runner.Current.Reason==StoryRunner.Wait.Cancelled &&
            runner.PendingMedia==null && runner.PendingStage==null;
        Log($"clean={clean} menu={MainMenu.instance!=null}");
        witness=null;
        if(!clean)
        {
            // Preserve stale state. Attempt exactly the same supported entry once.
            try
            {
                var next=VNManager.BeginStageTrial(StoryRunner.StageSample.Video);
                Log($"unexpectedReentry s={Hash(VNManager.Session)} r={Hash(next)}");
            }
            catch(InvalidOperationException ex)
            {
                Log($"refused s={Hash(VNManager.Session)} file={VNManager.Session.File!=null} sameTrial={VNManager.Session.Trial==runner} manager={VNManager.instance!=null} menu={MainMenu.instance!=null} reason={ex.Message}");
            }
            throw new InvalidDataException("session did not retire");
        }
    }
    static IEnumerator Run()
    {
        Guard();
        Application.logMessageReceived+=Observe;
        UnityEngine.SceneManagement.SceneManager.sceneUnloaded+=Unloaded;
        label="start";
        Log($"backend={SystemInfo.graphicsDeviceType} englishFirst={Flag("-englishFirst")} tokens={!Flag("-withoutTokens")}");
        for(int i=0;i<=6;i++)
            yield return Round(Flag("-englishFirst")!=(i%2==1),i,i==6);
        Guard();
        Check(errors==0 && homes==7,"observations");
    }
}
#endif
