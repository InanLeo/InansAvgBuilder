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
#endif
        internal VNGameSave File;
        internal List<Conversation> PendingQueue;
        internal readonly Dictionary<string, VariableStore.Database> Databases = VariableStore.CreateDatabases();
    }

    public class VNManager : MonoBehaviour
    {
        public static VNManager instance { get; private set; }

        // An empty scope keeps menu lookups independent of the last playthrough.
        internal static GameSession Session { get; private set; } = new GameSession();

        [SerializeField] private VisualNovelSO config;

        public Camera mainCamera;

        internal static void BeginSession(VNGameSave file, List<Conversation> queue = null)
        {
#if UNITY_EDITOR
            if (Session.Trial != null && DialogueSystem.instance != null)
                DialogueSystem.instance.conversationManager.StopConversation();
#endif
            Session = new GameSession { File = file, PendingQueue = queue };
            if (instance != null)
                instance.GetComponent<VNDatabaseLinkSetup>().SetupExternalLinks();
        }

#if UNITY_EDITOR
        // Only a disposable batch session may select this route. Normal New Game and Load never opt in.
        internal static StoryRunner BeginOpeningTrial()
        {
            if (!Application.isBatchMode || instance != null || Session.File != null || MainMenu.instance == null)
                throw new System.InvalidOperationException("Start an isolated opening trial from Main Menu.");
            Session = new GameSession { File = new VNGameSave(), Trial = new StoryRunner() };
            return Session.Trial;
        }
#endif

        private void Awake()
        {
            instance = this;
            if (Session.File == null)
                BeginSession(new VNGameSave());
            else
                GetComponent<VNDatabaseLinkSetup>().SetupExternalLinks();
        }

        private void OnDestroy()
        {
            if (instance != this)
                return;

#if UNITY_EDITOR
            Session.Trial?.Cancel();
#endif
            instance = null;
            Session = new GameSession();
        }

        private void Start()
        {
            LoadGame();
        }

        private void LoadGame()
        {
            if (VNGameSave.activeFile.newGame )//&& !MainMenu.instance.FlowChartNewgame
            {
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