using System;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Goldfish.Narrative.Editor
{
    // Temporary adapter for the isolated legacy player. Suppress only the known
    // player callbacks and screen-confirm button. The live Next action must
    // remain enabled so a change of device cannot hide a held key.
    // Replace this adapter when the runtime exposes an exclusive replay lease.
    internal sealed class WorkbenchInputFence : IDisposable
    {
        private readonly InputAction confirm;
        private readonly Button screen;
        private readonly bool interactable;
        private readonly PlayerInput player;
        private readonly DIALOGUE.PlayerInputManager callbacks;

        internal WorkbenchInputFence()
        {
            player = Object.FindFirstObjectByType<PlayerInput>();
            screen = GameObject.Find("ScreenClick")?.GetComponent<Button>();
            confirm = player ? player.actions.FindAction("Next") : null;
            callbacks = player ? player.GetComponent<DIALOGUE.PlayerInputManager>() : null;
            if (confirm == null || !confirm.enabled || !screen || !callbacks || !callbacks.isActiveAndEnabled)
                throw new InvalidOperationException("当前游戏缺少已核验的确认输入。");
            interactable = screen.interactable;
            callbacks.enabled = false;
            screen.interactable = false;
        }

        internal bool Owned => player && screen && player.actions.FindAction("Next") == confirm &&
            confirm.enabled && callbacks && !callbacks.enabled && !screen.interactable;

        internal bool Held => confirm.IsPressed() ||
            confirm.controls.Any(c => c is ButtonControl button && button.isPressed) ||
            (Mouse.current != null && Mouse.current.leftButton.isPressed);

        public void Dispose()
        {
            if (screen && !screen.interactable) screen.interactable = interactable;
            if (player && callbacks && !callbacks.enabled && player.actions.FindAction("Next") == confirm)
                callbacks.enabled = true;
        }
    }
}
