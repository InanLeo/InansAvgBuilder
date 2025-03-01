using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using DIALOGUE;
using CHARACTERS;
using UnityEditor;
using System.IO;
using VISUALNOVEL;

public class TestDialogueFile : MonoBehaviour

{
    [SerializeField] private TextAsset fileRoad = null;

    // Start is called before the first frame update
    void Start()
    {
        StartConversation();
        
    }
    void Update()
    {
        
    }

    // Update is called once per frame
    void StartConversation()
    {
        string fullPath = AssetDatabase.GetAssetPath(fileRoad);

        int resourcesIndex = fullPath.IndexOf("Resources/");
        string relativePath = fullPath.Substring(resourcesIndex + 10);

        string filePath = Path.ChangeExtension(relativePath, null);

        LoadFile(filePath);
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
