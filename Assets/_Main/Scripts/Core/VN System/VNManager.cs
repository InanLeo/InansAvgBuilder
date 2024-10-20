using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using DIALOGUE;


namespace VISUALNOVEL
{

   
    public class VNManager : MonoBehaviour
    {
        public static VNManager instance { get; private set; }
        public Camera mainCamera;

        private void Awake()
        {
            if (instance == null)
            {
                instance = this;

                
                VNDatabaseLinkSetup linkSetup = GetComponent<VNDatabaseLinkSetup>();
                linkSetup.SetupExternalLinks();

                VNGameSave.activeFile = new VNGameSave();
            }
            else
            {
                DestroyImmediate(gameObject);
            }
        }

        public void LoadFile(string filePath)
        {
            List<string> lines = new List<string>();
            TextAsset file = Resources.Load<TextAsset>(filePath);

            try
            {
                lines = FileManager.ReadTextAsset(file);
            }
            catch
            {
                Debug.LogError($"Dialogue file at path Resource/{filePath} does not exist");
                return;
            }

            DialogueSystem.instance.Say(lines, filePath);
        }
    }
}