// Disposable Windows QA only. Copy this file temporarily into Assets and build Main Menu then
// Game Scene with extraScriptingDefines GOLDFISH_S2_TRIAL, P0Isolation and a fresh GoldfishS2QA*
// product identity. Verify S2_Data/app.info, Addressables and the test assembly before launching.
// Never run in a real profile. Seed only S2_Data/gameData/vnconfig.cfg with en, all volumes zero,
// windowed and unsupported 99999x99999. Launch hidden with -force-d3d11 -screen-fullscreen 0
// -screen-width 960 -screen-height 540 -s2trial, then relaunch with -restart. Each run requires
// a new log, S2 FINISH failures=0 and exit 0. The renderer measures levels only and outputs silence.
#if GOLDFISH_S2_TRIAL && !UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Localization.Settings;
using UnityEngine.UI;
using History;
using DIALOGUE;

public sealed class SettingsAudioPlayer : MonoBehaviour
{
    string step;
    int failures;
    bool capturing;
    ConfigMenu menu => ConfigMenu.instance;
    VN_Configuration prefs => VN_Configuration.activeConfig;
    AudioManager sound => AudioManager.instance;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Enter()
    {
        AudioListener.volume = 0;
        if (Application.companyName != "P0Isolation" || !Application.productName.StartsWith("GoldfishS2QA") ||
            !Application.persistentDataPath.Replace('\\','/').EndsWith("/P0Isolation/" + Application.productName) ||
            !Application.dataPath.EndsWith("/S2_Data") || Application.isBatchMode ||
            !Environment.GetCommandLineArgs().Contains("-s2trial"))
        {
            Application.Quit(31);
            return;
        }
        Application.runInBackground = true;
        Application.targetFrameRate = 60;
        var root = new GameObject("Isolated S2 checks");
        DontDestroyOnLoad(root);
        root.AddComponent<SettingsAudioPlayer>();
    }

    void Check(bool ok, string name)
    {
        if (!ok) failures++;
        Debug.Log("S2 " + (ok ? "PASS " : "FAIL ") + name);
    }

    void Update()
    {
        if (Time.realtimeSinceStartup > 80) { Debug.LogError("S2 timeout " + step); Application.Quit(19); }
    }

    IEnumerator Display(string label)
    {
        step = label;
        yield return new WaitForSecondsRealtime(.25f);
        while (!menu.ui.resolution.interactable) yield return null;
        var size = $"{Screen.width}x{Screen.height}";
        Check(prefs.display_resolution == size && prefs.display_fullscreen == Screen.fullScreen &&
            menu.ui.resolution.options[menu.ui.resolution.value].text == size,
            $"{label} {size} full={Screen.fullScreen} stored={prefs.display_resolution}");
    }

    IEnumerator Start()
    {
        yield return null;
        step = "locale";
        yield return Display("startup");
        while (!LocalizationSettings.InitializationOperation.IsDone) yield return null;
        yield return null;
        bool restart = Environment.GetCommandLineArgs().Contains("-restart");
        string locale = restart ? "zh-Hans" : "en";
        Check(LocalizationSettings.SelectedLocale.Identifier.Code == locale && prefs.language == locale,"locale " + locale);
        foreach (string id in new[]{"MasterVolume","MusicVolume","SFXVolume","VoicesVolume"})
            Check(sound.masterMixer.audioMixer.GetFloat(id,out var db) && db <= -79.9f, id + " cold " + db);
        if (restart)
        {
            string expected = File.ReadAllText(Path.Combine(FilePaths.root,"expected"));
            Check(expected == prefs.display_resolution && !Screen.fullScreen && prefs.historyLogscale == .75f &&
                prefs.dialogueAutoReadSpeed == 1 && prefs.dialogueTextSpeed == .3f, "restart " + expected);
            Finish();
            yield break;
        }

        var ui = menu.ui;
        string actual = prefs.display_resolution;
        Check(actual != "99999x99999", "unsupported startup fallback");
        var selector = FindFirstObjectByType<LocalSelector>();
        selector.chineseButton.onClick.Invoke();
        selector.englishButton.onClick.Invoke();
        selector.chineseButton.onClick.Invoke();
        yield return new WaitForSecondsRealtime(.5f);
        while (!LocalizationSettings.InitializationOperation.IsDone) yield return null;
        Check(prefs.language == "zh-Hans" && LocalizationSettings.SelectedLocale.Identifier.Code == "zh-Hans",
            "last click zh-Hans");
        ui.Fullscreen.onClick.Invoke();
        yield return Display("fullscreen");
        Check(Screen.fullScreen, "fullscreen applied");
        ui.windowed.onClick.Invoke();
        yield return Display("window");
        Check(!Screen.fullScreen, "window applied");
        var index = ui.resolution.options.FindIndex(o=>o.text != prefs.display_resolution &&
            (o.text == "1280x720" || o.text == "1024x768" || o.text == "800x600"));
        Check(index>=0,"alternate size");
        if (index>=0)
        {
            string choice = ui.resolution.options[index].text;
            ui.resolution.value=index;
            yield return Display("dropdown");
            Check(prefs.display_resolution==choice,"resolution " + choice);
        }
        string known = prefs.display_resolution;
        // Deliberately interrupt the OS request before its readback. No invalid hardware modes.
        ui.Fullscreen.onClick.Invoke();
        yield return null;
        Screen.SetResolution(640,480,FullScreenMode.Windowed);
        yield return new WaitForSecondsRealtime(2f);
        yield return Display("rollback");
        Check(!Screen.fullScreen && prefs.display_resolution==known,"rollback to " + known);
        if (prefs.display_resolution != known)
        {
            ui.resolution.value=ui.resolution.options.FindIndex(o=>o.text==known);
            yield return Display("restore expected");
        }
        File.WriteAllText(Path.Combine(FilePaths.root,"expected"),prefs.display_resolution);
        const string wakeKey="Audio/Music/The_Wake_maou_bgm_piano41";
        var wake=Resources.Load<AudioClip>(wakeKey);
        var prior=sound.PlayTrack(wake,1,startingVolume:1);
        var active=sound.PlayTrack(wakeKey,1,startingVolume:1);
        Check(prior!=active && sound.PlayTrack(wake,1,startingVolume:1)==active,"active before fading menu track");
        sound.TryGetChannel(1)?.StopTrack(true);
        yield return new WaitForSecondsRealtime(2.3f);
        yield return null;
        step = "mix";
        Debug.Log($"S2 AUDIO start before dsp={AudioSettings.dspTime} focus={Application.isFocused} rate={AudioSettings.outputSampleRate} mode={AudioSettings.speakerMode} listeners={FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length} pause={AudioListener.pause}");
        Time.captureFramerate=60;
        capturing=AudioRenderer.Start();
        Check(capturing,"offline sink");
        if (capturing)
        {
            AudioListener.volume=1;
            var clip=Resources.Load<AudioClip>("Audio/SFX/RadioStatic");
            clip.LoadAudioData();
            while (clip.loadState == AudioDataLoadState.Loading) yield return null;
            foreach (var pair in new[]{(ui.MasterVolume,sound.masterMixer),(ui.musicVolume,sound.musicMixer),
                (ui.SFXVolume,sound.sfxMixer),(ui.VoiceVolume,sound.voiceMixer)})
            {
                var source=sound.PlaySoundEffect(clip,pair.Item2,.3f,1,true);
                ui.MasterVolume.value=1;
                double[] rms=new double[3];
                int i=0;
                foreach (float level in new[]{0f,.25f,1f})
                {
                    pair.Item1.value=level;
                    source.time=0;
                    yield return new WaitForSecondsRealtime(.15f);
                    int total=0, renders=0;
                    double sum=0;
                    int samples=0;
                    for(int f=0;f<30;f++)
                    {
                        yield return null;
                        int frames=AudioRenderer.GetSampleCountForCaptureFrame();
                        if (frames==0) frames=1024;
                        total+=frames;
                        if (frames<=0) continue;
                        using (var data=new NativeArray<float>(frames*2,Allocator.Temp))
                        {
                            if (!AudioRenderer.Render(data)) throw new InvalidOperationException("audio render failed");
                            renders++;
                            if (f<10) continue;
                            for(int j=0;j<data.Length;j++) sum+=data[j]*data[j];
                            samples+=data.Length;
                        }
                    }
                    sound.masterMixer.audioMixer.GetFloat("MasterVolume",out var master);
                    Debug.Log($"S2 AUDIO {pair.Item2.name} level={level} master={master} frames={total} renders={renders} dsp={AudioSettings.dspTime} time={source.time} state={clip.loadState} listener={AudioListener.volume} playing={source.isPlaying} gain={source.volume}");
                    Check(samples>0,"rendered stereo samples="+samples);
                    rms[i++]=Math.Sqrt(sum/Math.Max(samples,1));
                }
                source.Stop();
                Destroy(source.gameObject);
                Check(rms[0]<.00001 && rms[1]>rms[0]*10 && rms[2]>rms[1]*5,
                    pair.Item2.name+" RMS "+string.Join(",",rms));
            }
            AudioListener.volume=0;
            AudioRenderer.Stop();
            capturing=false;
        }
        Time.captureFramerate=0;
        ui.MasterVolume.value=ui.musicVolume.value=ui.SFXVolume.value=ui.VoiceVolume.value=0;
        ui.architectspeed.value=.3f;
        ui.autoreadSpeed.value=1;
        prefs.historyLogscale=.75f;
        prefs.Save();
        step="game";
        MainMenu.instance.ClickStartNewGame();
        while (!DialogueSystem.instance || !DialogueSystem.instance.prormpt.isShowing) yield return null;
        yield return Display("scene");
        Check(DialogueSystem.instance.autoReader.AutoDelay==.5f &&
            DialogueSystem.instance.conversationManager.architect.speedMultiplier==.3f,"game reading");
        var rain=sound.PlayTrack("Audio/Ambience/RainyMood",0,true,.25f,.25f,.8f);
        var snapshot=AudioData.Capture();
        var changed=sound.PlayTrack(rain.path,0,false,.5f,.5f,1.2f);
        Check(changed!=rain && !changed.loop && changed.volumeCap==.5f &&
            changed.root.GetComponent<AudioSource>().outputAudioMixerGroup==sound.musicMixer,"ambience routed to music");
        AudioData.Apply(snapshot);
        var restored=sound.channels[0].activeTrack;
        Check(restored.loop && restored.volumeCap==.25f && Mathf.Approximately(restored.pitch,.8f),"restore same-name ambience");
        step="video";
        var layer=GraphicPanelManager.instance.GetPanel("Cinematic").GetLayer(0,true);
        string path=FilePaths.resources_backgroundVideos+"ShotVedio01";
        var clipVideo=Resources.Load<UnityEngine.Video.VideoClip>(path);
        layer.SetVideo(clipVideo,useAudio:false,filePath:path,immediate:true);
        yield return Movie(layer,"muted");
        var captured=GraphicData.Capture().Where(p=>p.panelName=="Cinematic").ToList();
        var snap=captured.Single().layers.Single(l=>l.depth==0);
        snap.useAudio=true;
        var before=layer.currentGraphic;
        GraphicData.Apply(captured);
        Check(before==layer.currentGraphic && before.useAudio && before.audio.outputAudioMixerGroup==sound.masterMixer,"unmute in place");
        snap.useAudio=false;
        layer.Clear(immediate:true);
        GraphicData.Apply(captured);
        yield return Movie(layer,"restored");
        layer.Clear(immediate:true);
        yield return new WaitForSecondsRealtime(.55f);
        Finish();
    }

    IEnumerator Movie(GraphicLayer layer,string label)
    {
        var g=layer.currentGraphic;
        float deadline=Time.realtimeSinceStartup+6;
        while (g.video.frame<2 && Time.realtimeSinceStartup<deadline) yield return null;
        Check(g.video.frame>=2 && g.video.isPlaying && !g.useAudio && g.audio.outputAudioMixerGroup==sound.masterMixer,
            label+" frame="+g.video.frame+" playing="+g.video.isPlaying+" muted="+!g.useAudio);
    }

    void Finish()
    {
        Debug.Log("S2 FINISH failures="+failures);
        Application.Quit(failures);
    }
}
#endif
