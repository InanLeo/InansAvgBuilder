using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using DIALOGUE;


namespace VISUALNOVEL
{
    internal sealed class GameSession
    {
#if UNITY_EDITOR
        internal StoryRunner Trial;
        internal object Presentation = new object();
#endif
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
        internal StoryRunner Route;
        internal StoryRunner ActiveChapter => Route ??
#if UNITY_EDITOR
            (Trial?.ChapterTrial == true ? Trial : null);
#else
            null;
#endif
#endif
        internal VNGameSave File;
        // A menu selection is not an active file. Keep it detached until the destination exists.
        internal VNGameSave MenuLoad;
        internal List<Conversation> PendingQueue;
        internal readonly Dictionary<string, VariableStore.Database> Databases = VariableStore.CreateDatabases();
    }

    public partial class VNManager : MonoBehaviour
    {
        public static VNManager instance { get; private set; }

        // An empty scope keeps menu lookups independent of the last playthrough.
        internal static GameSession Session { get; private set; } = new GameSession();

        [SerializeField] private VisualNovelSO config;

        public Camera mainCamera;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearMenuLoad() => Session.MenuLoad = null;

        internal static bool StageMenuLoad(VNGameSave file)
        {
            if (!MainMenu.instance || instance || file.resumeVersion != 1) return false;
            Session.MenuLoad = file;
            return true;
        }

        internal static VNGameSave TakeRejectedMenuLoad()
        {
            if (!MainMenu.instance) return null;
            var rejected = Session.MenuLoad;
            Session.MenuLoad = null;
            return rejected;
        }

        internal static void BeginSession(VNGameSave file, List<Conversation> queue = null)
        {
#if UNITY_EDITOR
            if (StagingResume)
                throw new System.InvalidOperationException("恢复验证尚未结束，请稍后再试。");
            if (Session.Trial != null && DialogueSystem.instance != null)
                DialogueSystem.instance.conversationManager.StopConversation();
#endif
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
            if (Session.Route != null)
            {
                if (DialogueSystem.instance != null) DialogueSystem.instance.conversationManager.StopConversation();
                else Session.Route.Cancel();
                if (COMMANDS.CommandManager.instance != null)
                    COMMANDS.CommandManager.instance.ReleaseOperationOwnership();
            }
#endif
            Session = new GameSession { File = file, PendingQueue = queue };
#if UNITY_EDITOR
            if (Application.isBatchMode && Application.companyName == "P0Isolation" &&
                Application.productName.StartsWith("GoldfishP5QA", System.StringComparison.Ordinal) &&
                file?.newGame == true && queue == null && instance == null && MainMenu.instance != null &&
                System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-goldfishChapterTrial") >= 0)
                Session.Trial = StoryRunner.ForChapters();
#endif
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
            if (Session.ActiveChapter == null && file?.newGame == true && queue == null && instance == null &&
                MainMenu.instance != null && ConversationManager.YuriRouteRequested())
                Session.Route = StoryRunner.ForChapters();
#endif
            if (instance != null)
                instance.GetComponent<VNDatabaseLinkSetup>().SetupExternalLinks();
        }

#if UNITY_EDITOR
        // Only a disposable batch session may select this route. Normal New Game and Load never opt in.
        internal static StoryRunner BeginStageTrial(StoryRunner.StageSample sample)
        {
            if (Application.companyName != "P0Isolation")
                throw new System.InvalidOperationException("仅允许在隔离测试副本中启动舞台试验。");
            return BeginTrial(new StoryRunner(sample));
        }

        internal static StoryRunner BeginStageReplay(StoryRunner prepared)
        {
            if (Application.companyName != "P0Isolation" || prepared?.CanStartReplay != true)
                throw new System.InvalidOperationException("仅允许在隔离副本中复现已确认的舞台。");
            return BeginTrial(prepared);
        }

        internal static StoryRunner BeginOpeningTrial() => BeginTrial(new StoryRunner());
        internal static StoryRunner BeginFlowerTrial() => BeginTrial(new StoryRunner(true));
        internal static StoryRunner BeginInputTrial(Conversation source) => BeginTrial(new StoryRunner(source));

        private static StoryRunner BeginTrial(StoryRunner runner)
        {
            if (!Application.isBatchMode || instance != null || Session.File != null || MainMenu.instance == null)
                throw new System.InvalidOperationException("Start an isolated trial from Main Menu.");
            Session = new GameSession { File = new VNGameSave(), Trial = runner };
            return Session.Trial;
        }
#endif

        private void Awake()
        {
            instance = this;
#if UNITY_EDITOR
            if (TakePendingResume()) return;
#endif
            if (Session.MenuLoad != null) return;
            if (Session.File == null)
                BeginSession(new VNGameSave());
            else
                GetComponent<VNDatabaseLinkSetup>().SetupExternalLinks();
        }

        private void OnDestroy()
        {
            if (!ReferenceEquals(instance, this)) return;
            if (Session.MenuLoad != null)
            {
                // A rejected destination never owned the menu session or its variables.
                instance = null;
                return;
            }
#if UNITY_EDITOR
            // Detached preparation has not replaced the previous live session.
            if (RetirePendingResume()) return;
#endif
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
            var outgoing = Session;
            try
            {
#if UNITY_EDITOR
                outgoing.Trial?.Cancel();
#endif
                outgoing.Route?.Cancel();
            }
            finally
            {
                if (ReferenceEquals(instance, this))
                {
                    instance = null;
                    if (Session == outgoing) Session = new GameSession();
                }
            }
#else
            instance = null;
            Session = new GameSession();
#endif
        }

        private void Start()
        {
#if UNITY_EDITOR
            if (staging != null)
            {
                StartCoroutine(ActivateResume());
                return;
            }
#endif
            LoadGame();
        }

#if UNITY_EDITOR
        public static System.Func<Conversation> DirectorPreview;
#endif
        private void LoadGame()
        {
            if (Session.MenuLoad != null)
            {
                if (!Session.MenuLoad.TryActivateFromMenu())
                    UnityEngine.SceneManagement.SceneManager.LoadScene(MainMenu.MAIN_MENU_SCENE);
                return;
            }
            if (VNGameSave.activeFile.newGame )//&& !MainMenu.instance.FlowChartNewgame
            {
#if UNITY_EDITOR
                if (FilePaths.DirectorRoot != null)
                {
                    var preview = DirectorPreview?.Invoke();
                    if (preview != null) DialogueSystem.instance.Say(preview);
                    else UnityEditor.EditorApplication.ExitPlaymode();
                    return;
                }
                if (Session.Trial?.InputSource != null)
                {
                    DialogueSystem.instance.Say(Session.Trial.InputSource);
                    return;
                }
                if (Session.Trial?.VideoTrial == true)
                {
                    const string key = StoryRunner.VideoKey;
                    var asset = Resources.Load<TextAsset>(key);
                    if (asset == null)
                    {
                        Session.Trial.Reject(key, 1, "找不到视频试验章节。");
                        Debug.LogWarning(Session.Trial.Diagnostic);
                        return;
                    }
                    DialogueSystem.instance.Say(FileManager.ReadConversation(asset, key));
                    return;
                }
                if (Session.Trial?.FlowerTrial == true)
                {
                    const string key = StoryRunner.FlowerKey;
                    var asset = Resources.Load<TextAsset>(key);
                    if (asset == null || UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale.Identifier.Code != "zh-Hans")
                    {
                        Session.Trial.Reject(key, 1, "请确认送花样例资源存在，并使用简体中文。");
                        Debug.LogWarning(Session.Trial.Diagnostic);
                        return;
                    }
                    DialogueSystem.instance.Say(FileManager.ReadConversation(asset, key));
                    return;
                }
#endif
                Conversation start = FileManager.ReadConversation(config.StartingFile);
                DialogueSystem.instance.Say(start);
               // MainMenu.instance.pureNewGame = false;
            }
      
            else
            {
                VNGameSave.activeFile.Activate();
            }
        }

        
    }
}
