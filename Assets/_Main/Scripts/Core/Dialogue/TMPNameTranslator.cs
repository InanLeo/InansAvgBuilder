using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class TMPNameTranslator : MonoBehaviour
{
    [Header("引用需要检测的 TextMeshPro 对象")]
    public TMP_Text otherTMP;

    private TMP_Text currentTMP;

    // 英文名字到中文名字的映射表
    private Dictionary<string, string> nameTranslations = new Dictionary<string, string>()
    {
        { "Natasha", "娜塔莎" },
        { "Yuri", "侑里" },
        { "Asako", "浅子" },
        { "Takano Shou", "高野 翔" },
        { "Takano Yoshiko", "高野 喜子" },
        { "Little Tsumugi", "高野 紬" },
        { "Kiyooka Natasha", "清岗 娜塔莎" },
        { "Kiyooka Subaru", "清岗 昴" },
        { "Kiyooka Chiemi", "清岗 千惠美" },
        { "Honda Gaku", "本多 岳" },
        { "Honda", "本多" },
        { "Honda Yuuichiro", "本多 雄一郎" },
        { "Sugawa Touko", "栖川 透子" },
        { "Yamashita", "山下" },
        { "Kiyooka", "千惠美" },
        { "Client", "客户" },
        { "Train anouncement", "列车播报" },
        { "Passenger", "乘客" },
        { "Unknown", "未知" },
        { "Yuri Dad", "侑里 父亲" },
        { "Honda Mom", "本多 母亲" },


        { "Oda Takafumi", "尾田 孝文" }

    };

    private string lastCheckedName = "";

    void Awake()
    {
        currentTMP = GetComponent<TMP_Text>();
        if (currentTMP == null)
        {
            Debug.LogError("当前物体上缺少 TMP_Text 组件！");
        }
    }

    void Update()
    {
        if (otherTMP == null) return;

        string otherName = otherTMP.text.Trim();

        // 如果文本改变了，进行检查并翻译
        if (otherName != lastCheckedName)
        {
            lastCheckedName = otherName;
            UpdateNameTranslation(otherName);
        }
    }

    /// <summary>
    /// 根据映射表更新当前TextMeshPro的文本
    /// </summary>
    /// <param name="name">检测到的名字</param>
    private void UpdateNameTranslation(string name)
    {
        if (nameTranslations.ContainsKey(name))
        {
            currentTMP.text = nameTranslations[name];
        }
        else
        {
            // 如果没有对应翻译，保持原文本或显示提示
            currentTMP.text = null;
        }
    }
}

