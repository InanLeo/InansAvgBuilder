using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GraphicPanelManager : MonoBehaviour
{
    public static GraphicPanelManager instance { get; private set; }

    [SerializeField] private GraphicPanel[] allPanels;

    public const float DEFAULT_TRANSITION_SPEED = 0;

    private void Awake()
    {
        if (instance == null)
        {
            instance = this;


        }
        else
        {
            DestroyImmediate(gameObject);
        }
    }

    public GraphicPanel GetPanel(string name)
    {
        name = name.ToLower();
        foreach(var panel in allPanels)
        {
            if(panel.panelName.ToLower() == name)
            {
                return panel;
            }

          
        }
        return null;
    }
}
