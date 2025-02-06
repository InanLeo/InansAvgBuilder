using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using DIALOGUE;


namespace VISUALNOVEL
{

   
    public class VNManager : MonoBehaviour
    {
        public static VNManager instance { get; private set; }

        [SerializeField] private VisualNovelSO config;

        public Camera mainCamera;

        private void Awake()
        {
           
                instance = this;

                
                VNDatabaseLinkSetup linkSetup = GetComponent<VNDatabaseLinkSetup>();
                linkSetup.SetupExternalLinks();

                if (VNGameSave.activeFile == null)
                {
                    VNGameSave.activeFile = new VNGameSave();
                }


               
           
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
            else if (VNGameSave.activeFile.newGame && MainMenu.instance.FlowChartNewgame)
            {
                List<string> lines = FileManager.ReadTextAsset(config.FlowChartChoice);
                Conversation start = new Conversation(lines);
                DialogueSystem.instance.Say(start);
                MainMenu.instance.pureNewGame = false;
            }
            else
            {
                VNGameSave.activeFile.Activate();
            }
        }

        
    }
}