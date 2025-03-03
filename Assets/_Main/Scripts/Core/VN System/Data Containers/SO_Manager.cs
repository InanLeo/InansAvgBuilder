using UnityEngine;
using UnityEngine.UI;

public class SO_Manager : MonoBehaviour
{
    // 引用配置脚本对象（VisualNovelSO）
    public VisualNovelSO visualNovelConfig;

    // UI元素
  //  public Button changeButtonHonda;

    // 示例：改变起始文件
  //  [SerializeField] public TextAsset HondAsset;

    void Start()
    {
        // 为按钮添加监听器
     //   changeButtonHonda.onClick.AddListener(OnButtonClick);
    }

    void OnButtonClick()
    {
        // 修改配置项的值
        if (visualNovelConfig != null)
        {
         //   visualNovelConfig.FlowChartChoice = HondAsset;
            
        }
    }
}

