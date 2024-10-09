using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using System.IO;
using VISUALNOVEL;

public class SaveLoadSlot : MonoBehaviour
{
    public GameObject root;
    public RawImage PreviewImage;
    public TextMeshProUGUI titleText;
    public Button deleteButton;
    public Button saveButton;
    public Button loadButton;

    [HideInInspector] public int fileNumber = 0;
    [HideInInspector] public string filePath = "";

    public void PopulatedDetails(SaveAndLoadMenu.MenuFunction function)
    {
        if (File.Exists(filePath))
        {
            VNGameSave file = VNGameSave.Load(filePath,false);
            populatgeDetailsFromFile(function, file);
        }
        else
        {
            populatgeDetailsFromFile(function, null);
        }
    }

    private void populatgeDetailsFromFile(SaveAndLoadMenu.MenuFunction function, VNGameSave file)
    {
        if (file == null)
        {
            titleText.text = $"{fileNumber}. EMPTY FILE";
            deleteButton.gameObject.SetActive(false);
            loadButton.gameObject.SetActive(false);

            saveButton.gameObject.SetActive(function == SaveAndLoadMenu.MenuFunction.save);
            PreviewImage.texture = SaveAndLoadMenu.instance.emptyFileImage;
        }
        else
        {

        }
    }

}
