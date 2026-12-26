using System.Threading;
using Cysharp.Threading.Tasks;
using GameCore.Kernel;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GameCore.Inputs
{
    public enum InputDeviceKind : byte
    {
        Touch = 0,
        KeyboardMouse = 1,
        /// <summary>A controller of unknown make. Prompts use the Xbox names.</summary>
        Gamepad = 2,
        Xbox = 3,
        PlayStation = 4,
        Switch = 5
    }

    public enum InputContext : byte
    {
        /// <summary>Every action map is enabled. UI is for pointers only: nothing is focused, so a gamepad button cannot click the HUD.</summary>
        Gameplay = 0,
        /// <summary>Only the "UI" map is enabled. Keyboard and gamepad move the focus, Cancel goes back.</summary>
        UI = 1
    }

    public enum InputRebindStatus : byte
    {
        Completed = 0,
        /// <summary>Escape, timeout or cancellation token. The binding is unchanged.</summary>
        Cancelled = 1,
        /// <summary>The control is already used by <see cref="InputRebindResult.Conflict"/>. The binding is unchanged.</summary>
        Conflict = 2,
        /// <summary>The action has no binding for the current device (for example on touch).</summary>
        Unavailable = 3
    }

    public readonly struct InputRebindResult
    {
        public readonly InputRebindStatus Status;
        public readonly InputAction Conflict;
        public InputRebindResult(InputRebindStatus status, InputAction conflict = null) { Status = status; Conflict = conflict; }
    }

    /// <summary>The player started using another device.</summary>
    public readonly struct InputDeviceChangedEvent : IEvent
    {
        public readonly InputDeviceKind Device;
        public InputDeviceChangedEvent(InputDeviceKind device) => Device = device;
    }

    /// <summary>The controller in use was unplugged or ran out of battery. Open the pause menu here.</summary>
    public readonly struct GamepadLostEvent : IEvent { }

    public interface IInputService
    {
        InputActionAsset Actions { get; }
        InputDeviceKind Device { get; }
        bool IsGamepad { get; }

        /// <summary>What the game asks for. An open popup switches to <see cref="InputContext.UI"/> until it closes (see settings).</summary>
        InputContext Context { get; set; }
        /// <summary><see cref="Context"/>, or UI while a popup is open.</summary>
        InputContext ActiveContext { get; }

        bool RumbleEnabled { get; set; }
        /// <summary>Vibrates the controller in use; ignored on other devices. A new call replaces the running one.</summary>
        void Rumble(float lowFrequency, float highFrequency, float seconds);

        /// <summary>Name of the control for the device in use: "A", "Cross", "Space", "W/A/S/D". Empty on touch or when unbound.</summary>
        string GetPrompt(InputAction action);
        /// <summary>Icon from the settings' icon set, or null.</summary>
        Sprite GetIcon(InputAction action);

        /// <summary>Index in action.bindings of the first binding for the device in use, or -1.</summary>
        int FindBinding(InputAction action);
        /// <summary>
        /// Waits for the player to press a control and binds it. Without an index, rebinds the binding of the device in use.
        /// Pass the index of a composite part to rebind one direction. Saved automatically.
        /// </summary>
        UniTask<InputRebindResult> RebindAsync(InputAction action, int bindingIndex = -1, CancellationToken ct = default);
        void ResetBindings();
    }
}
