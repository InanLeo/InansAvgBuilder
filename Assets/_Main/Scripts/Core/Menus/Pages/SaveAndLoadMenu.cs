using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class SaveAndLoadMenu : MenuPage
{
    private const int MAX_FILES = 99;

    public enum MenuFunction {save,load}
    private MenuFunction menuFunction = MenuFunction.save;

    public SaveLoadSlot[] SaveLoadSlots;
    // Start is called before the first frame update
    void Start()
    {
        
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
