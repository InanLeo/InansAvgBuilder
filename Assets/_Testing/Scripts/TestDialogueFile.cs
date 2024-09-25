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

        VNManager.instance.LoadFile(filePath);
    }
}
