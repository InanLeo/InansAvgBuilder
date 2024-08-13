using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Rendering.DebugUI;

public class TestGraphicPanel : MonoBehaviour
{
    // Start is called before the first frame update
    void Start()
    {
        StartCoroutine(Running());

        
    }

    IEnumerator Running()
    {
        

        GraphicPanel panel = GraphicPanelManager.instance.GetPanel("Background");
        GraphicLayer layer = panel.GetLayer(0, true);

        yield return new WaitForSeconds(1);

        Texture blendTex = Resources.Load<Texture>("Graphics/Transition Effects/hurricane");
        layer.SetTexture("Graphics/BG Images/2", transitionSpeed :0.2f,blendingTexture: blendTex);

        layer.SetVideo("Graphics/BG Videos/Fantasy Landscape",transitionSpeed : 0.1f,useAudio:true);
        
        yield return new WaitForSeconds(3);

       
    }


    // Update is called once per frame
    void Update()
    {
        
    }
}
