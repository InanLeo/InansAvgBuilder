using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class CopyActive : MonoBehaviour
{
    // 目标UI对象的 RectTransform
    public GameObject Self;
    public GameObject target;

   

    void Start()
    {
        
    }

    void CopyProperties()
    {
        
        Self.SetActive(target.activeSelf);
    }

    void Update()
    {

        CopyProperties();
    }
}
