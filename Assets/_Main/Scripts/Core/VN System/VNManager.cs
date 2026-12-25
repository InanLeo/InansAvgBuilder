using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using DIALOGUE;


namespace VISUALNOVEL
{
    internal sealed class GameSession
    {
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
            Session = new GameSession { File = file, PendingQueue = queue };
            if (instance != null)
                instance.GetComponent<VNDatabaseLinkSetup>().SetupExternalLinks();
        }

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
                List<string> lines = FileManager.ReadTextAsset(config.StartingFile);
                Conversation start = new Conversation(lines);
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