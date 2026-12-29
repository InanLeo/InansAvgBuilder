using System;
using System.Collections;
using System.Collections.Generic;
using History;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;


namespace DIALOGUE
{
    internal sealed class InputRouter
    {
        private int blockedFrame = -1;
        private bool waitingForRelease;
        private InputAction next;

        internal static bool MenuOwnsInput => WhiteScreenController.Blocking ||
            (VNMenuManager.instance != null && VNMenuManager.instance.IsOpen) ||
            (UIConfirmationMenu.instance != null && UIConfirmationMenu.instance.IsOpen);

        internal static void MenuClosed()
        {
            var dialogue = DialogueSystem.instance;
            if (dialogue != null)
            {
#if UNITY_EDITOR
                dialogue.Inputs.ResumeInputEpoch++;
#endif
                dialogue.Inputs.WaitForRelease();
            }
        }

        internal void Bind(InputAction confirm)
        {
            next = confirm;
            waitingForRelease = ConfirmHeld();
        }

        private bool ConfirmHeld()
        {
            // A newly enabled Button action can be idle while a bound key is already down.
            if (next == null)
                return false;

            foreach (var control in next.controls)
                if (control is ButtonControl button && button.isPressed)
                    return true;

            return next.IsPressed();
        }

        internal void WaitForRelease()
        {
            InvalidateHold();
            blockedFrame = Time.frameCount;
            waitingForRelease = ConfirmHeld();
        }

        internal void CheckRelease()
        {
            if (waitingForRelease && !ConfirmHeld())
                waitingForRelease = false;
        }

        private bool focused = true;
        private double lastBlock;
        internal bool AllowsPress(double time) => focused && time >= lastBlock;
        internal int Epoch { get; private set; }
        internal void InvalidateHold()
        {
            Epoch++;
            lastBlock = Time.realtimeSinceStartupAsDouble;
        }

#if UNITY_EDITOR
        internal int ResumeInputEpoch { get; private set; }
        // Staging intentionally disables CanRoute. Check competing owners separately.
        internal bool AllowsResume(bool choice) => focused && !MenuOwnsInput && !LogOpen &&
            (InputPanel.instance == null || !InputPanel.instance.isWaitingOnUserInput) &&
            (ChoicePanel.instance != null && ChoicePanel.instance.isWaitingOnUserChoice == choice);
        internal bool HasFocus => focused;
        internal bool WaitingForRelease => waitingForRelease;
#endif
        private static bool LogOpen => HistoryManager.instance != null &&
            HistoryManager.instance.logManager != null && HistoryManager.instance.logManager.isOpen;

        private static bool PanelOpen =>
            (ChoicePanel.instance != null && ChoicePanel.instance.isWaitingOnUserChoice) ||
            (InputPanel.instance != null && InputPanel.instance.isWaitingOnUserInput);

        internal bool ReadingPaused => !focused || MenuOwnsInput || LogOpen || PanelOpen ||
            DialogueSystem.instance && DialogueSystem.instance.UserHidden;

        internal void SetFocus(bool value)
        {
            if (focused == value)
                return;

#if UNITY_EDITOR
            if (!value) ResumeInputEpoch++;
#endif
            InvalidateHold();
            focused = value;
            if (focused)
                WaitForRelease();
        }

        private bool CanInteract =>
#if UNITY_EDITOR
            !VISUALNOVEL.VNManager.StagingResume &&
#endif
            focused && !MenuOwnsInput && !waitingForRelease && blockedFrame != Time.frameCount;
        internal bool CanSubmitPanel => CanInteract && !LogOpen;
        internal bool CanToggleLog => CanInteract && (LogOpen || !PanelOpen);
        internal bool CanRoute => CanSubmitPanel && !PanelOpen;

        internal bool TryConfirm()
        {
            if (!CanRoute)
                return false;

            // Keyboard and the screen button can report the same submit in one frame.
            blockedFrame = Time.frameCount;
            return true;
        }
    }

    public class PlayerInputManager : MonoBehaviour
    {
        private PlayerInput input;
        private InputAction hide;

        private List<(InputAction action, Action<InputAction.CallbackContext> command)> actions = new List<(InputAction action, Action<InputAction.CallbackContext> command)>();

        // Start is called before the first frame update
        private void Awake()
        {
            input = GetComponent<PlayerInput>();

            InitializaAction();
            hide = new InputAction("ToggleDialogue", InputActionType.Button, "<Keyboard>/h");
            hide.performed += ToggleDialogue;
        }

        private void Start()
        {
            if (DialogueSystem.instance != null)
                DialogueSystem.instance.Inputs.Bind(input.actions["Next"]);
        }

        private void InitializaAction()
        {
            actions.Add((input.actions["Next"], OnNext));
            actions.Add((input.actions["HistoryBack"], OnHistoryBack));
            actions.Add((input.actions["HistoryForward"], OnHistoryForward));
            actions.Add((input.actions["HistoryLogs"], OnHistoryToggleLog));
        }

        private void ToggleDialogue(InputAction.CallbackContext context)
        {
            if (DialogueSystem.instance) DialogueSystem.instance.ToggleUserView();
        }

        private void OnDestroy()
        {
            hide.performed -= ToggleDialogue;
            hide.Dispose();
        }

        private void OnEnable()
        {
            hide.Enable();
            input.actions["HistoryBack"].canceled += ReleaseBack;
            input.actions["HistoryForward"].canceled += ReleaseForward;
            foreach (var inputAction in actions)
            {
                inputAction.action.performed += inputAction.command;
            }
        }

        private static void ReleaseBack(InputAction.CallbackContext context)
        {
            if (HistoryManager.instance) HistoryManager.instance.ReleaseHold(-1);
        }

        private static void ReleaseForward(InputAction.CallbackContext context)
        {
            if (HistoryManager.instance) HistoryManager.instance.ReleaseHold(1);
        }

        private void OnDisable()
        {
            hide.Disable();
            input.actions["HistoryBack"].canceled -= ReleaseBack;
            input.actions["HistoryForward"].canceled -= ReleaseForward;
            if (HistoryManager.instance) HistoryManager.instance.ReleaseHold();
            foreach (var inputAction in actions)
            {
                inputAction.action.performed -= inputAction.command;
            }
        }


        public void OnNext(InputAction.CallbackContext c)
        {
            var dialogue = DialogueSystem.instance;
            if (dialogue != null)
                dialogue.ConfirmAt(c.time);
        }

        private static bool CanUseHistory => DialogueSystem.instance != null &&
            DialogueSystem.instance.Inputs.CanRoute && HistoryManager.instance != null;

        public void OnHistoryBack(InputAction.CallbackContext c)
        {
            if (CanUseHistory)
                HistoryManager.instance.StartHold(-1, c.action);
        }

        public void OnHistoryForward(InputAction.CallbackContext c)
        {
            if (CanUseHistory)
                HistoryManager.instance.StartHold(1, c.action);
        }

        public void OnHistoryToggleLog(InputAction.CallbackContext c)
        {
            if (DialogueSystem.instance == null || DialogueSystem.instance.UserHidden || HistoryManager.instance == null ||
                !DialogueSystem.instance.Inputs.CanToggleLog)
                return;

            var logs = HistoryManager.instance.logManager;

            if (!logs.isOpen)
            {
                HistoryManager.instance.logManager.Open();
            }
            else
            {
                HistoryManager.instance.logManager.Close();
            }
           
        }
    }
}
