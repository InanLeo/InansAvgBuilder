using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using DIALOGUE;

// Singleton instance of InputPanel
// InputPanel的单例实例
public class InputPanel : MonoBehaviour
{
    
    public static InputPanel instance { get; private set; } = null;

    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private Button accpectButton;
    [SerializeField] private TMP_InputField inputField;

    private CanvasGroupController cg;

    
    public bool isWaitingOnUserInput { get; private set; }

    public string lastInput { get; private set; } = string.Empty;

    
#if UNITY_EDITOR
    // A hide without an accepted click must never reuse lastInput from a previous request.
    internal sealed class TrialRequest
    {
        internal string Accepted;
    }

    internal TrialRequest ActiveTrial { get; private set; }

    internal TrialRequest ShowTrial(string title)
    {
        Show(title);
        return ActiveTrial = new TrialRequest();
    }
#endif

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

    // Start is called before the first frame update
    // Start在第一次帧更新之前调用
    void Start()
    {
       
        // Initialize CanvasGroupController with the current instance and canvas group
        // 使用当前实例和CanvasGroup初始化CanvasGroupController
        cg = new CanvasGroupController(this, canvasGroup);

        // Set the initial alpha of the canvas group to 0 (fully transparent)
        // 将CanvasGroup的初始alpha设置为0（完全透明）
        cg.alpha = 0;

        // Set the canvas state to inactive
        // 将画布状态设置为不活动
        cg.SetInteractabelState(active: false);

        // Initially deactivate the accept button
        // 最初禁用接受按钮
        accpectButton.gameObject.SetActive(false);

        // Add listener for input field value changes
        // 添加监听器以监听输入字段的值更改
        inputField.onValueChanged.AddListener(OnInputChange);

        // Add listener for accept button click events
        // 添加监听器以监听接受按钮的点击事件
        accpectButton.onClick.AddListener(OnAcceptInput);
    }

    // Method to show the input panel with a title
    // 用标题显示输入面板的方法
    public void Show(string title)
    {
#if UNITY_EDITOR
        ActiveTrial = null;
#endif
        DialogueSystem.instance.HideDL();
        titleText.text = title;

        // Clear any previous input text
        // 清除任何先前的输入文本
        inputField.text = string.Empty;

        // Show the canvas group using the controller
        // 使用控制器显示CanvasGroup
        cg.Show();

        // Set the canvas state to active
        // 将画布状态设置为活动
        cg.SetInteractabelState(active: true);

        // Indicate that the system is now waiting for user input
        // 表明系统现在正在等待用户输入
        isWaitingOnUserInput = true;
    }

    // Method to hide the input panel
    // 隐藏输入面板的方法
    public void Hide()
    {
#if UNITY_EDITOR
        ActiveTrial = null;
#endif
        DialogueSystem.instance.ShowDL();
        cg.Hide();

        // Set the canvas state to inactive
        // 将画布状态设置为不活动
        cg.SetInteractabelState(active: false);

        // Indicate that the system is no longer waiting for user input
        // 表明系统不再等待用户输入
        isWaitingOnUserInput = false;
        DialogueSystem.instance.Inputs.WaitForRelease();
    }

    // Method called when the accept button is clicked
    // 点击接受按钮时调用的方法
    public void OnAcceptInput()
    {
        // Return if the input field is empty
        // 如果输入字段为空则返回
        if (!isWaitingOnUserInput || !DialogueSystem.instance.Inputs.CanSubmitPanel || !HasValidText())
            return;

        // Store the user's input
        // 存储用户的输入
        lastInput = inputField.text;
#if UNITY_EDITOR
        if (ActiveTrial != null) ActiveTrial.Accepted = lastInput;
#endif

        // Hide the input panel
        // 隐藏输入面板
        Hide();
    }

    // Method to set the canvas group's interactability and raycasting state
    // 设置CanvasGroup的可交互性和光线投射状态的方法
    

    // Method called when the input field value changes
    // 当输入字段值更改时调用的方法
    public void OnInputChange(string value)
    {
        // Activate the accept button only if there is valid text
        // 仅当有有效文本时才激活接受按钮
        accpectButton.gameObject.SetActive(HasValidText());
    }

    // Method to check if the input field contains valid text
    // 检查输入字段是否包含有效文本的方法
    private bool HasValidText()
    {
        return inputField.text != string.Empty;
    }
}
