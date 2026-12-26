using System;
using GameCore.Abstractions;
using GameCore.Kernel;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace GameCore.Inputs
{
    /// <summary>
    /// Input events only take notes; everything is applied in <see cref="UnscaledTick"/>. Reacting inside an input event is not
    /// safe: hiding an on-screen stick, for example, removes its device while the Input System is still processing it.
    /// </summary>
    public sealed partial class InputService : IInputService, IInitializable, IUnscaledTickable, IDisposable
    {
        private const float MouseSwitchPixels = 12f; // ignores a bumped desk

        private readonly GameCoreInputSettings _settings;
        private readonly IEventBus _events;
        private readonly IUIService _ui;
        private readonly IUIFocusService _focus;
        private readonly IStorageService _storage;
        private readonly ILogService _log;

        private DefaultInputActions _ownActions;
        private InputAction _navigate, _submit, _cancel;
        private EventSystem _eventSystem;
        private Gamepad _pad;
        private Gamepad _rumblePad;
        private InputDeviceKind _seenDevice;
        private float _mouseTravel;
        private float _rumbleLeft;
        private bool _keyboardNavigation;
        private bool _backPressed;
        private bool _padLost;
        private bool _started;

        /// <summary>The running service, for components that may be enabled before the game has booted. Null before that.</summary>
        public static InputService Active { get; private set; }
        /// <summary>The service started, or the device or the bindings changed: refresh prompts.</summary>
        public static event Action Changed;

        public InputService(GameCoreInputSettings settings, IEventBus events, IUIService ui = null, IUIFocusService focus = null,
            IStorageService storage = null, ILogService log = null)
        {
            _settings = settings != null ? settings : ScriptableObject.CreateInstance<GameCoreInputSettings>();
            _events = events ?? throw new ArgumentNullException(nameof(events));
            _ui = ui;
            _focus = focus;
            _storage = storage;
            _log = log;
        }

        public InputActionAsset Actions { get; private set; }
        public InputDeviceKind Device { get; private set; }
        public bool IsGamepad => Device >= InputDeviceKind.Gamepad;
        public InputContext Context { get; set; }
        public InputContext ActiveContext { get; private set; }
        public bool RumbleEnabled { get; set; } = true;

        public void Initialize()
        {
            if (_started) return;
            _started = true;

            Actions = _settings.Actions != null ? _settings.Actions : InputSystem.actions;
            if (Actions == null)
            {
                _ownActions = new DefaultInputActions();
                Actions = _ownActions.asset;
            }
            LoadBindings();

            _navigate = Actions.FindAction("UI/Navigate");
            _submit = Actions.FindAction("UI/Submit");
            _cancel = Actions.FindAction("UI/Cancel");
            if (_navigate == null || _submit == null || _cancel == null)
                _log?.Error($"'{Actions.name}' needs a \"UI\" map with Navigate, Submit and Cancel. Menus will not work with keyboard or gamepad.", "Input");
            if (_navigate != null) _navigate.performed += OnNavigation;
            if (_submit != null) _submit.performed += OnNavigation;
            if (_cancel != null) _cancel.performed += OnCancel;

            Device = _seenDevice = GuessDevice();
            Context = _settings.StartContext;
            ActiveContext = Context;
            ApplyContext();

            InputSystem.onEvent += OnInputEvent;
            InputSystem.onDeviceChange += OnDeviceChange;
            Application.focusChanged += OnApplicationFocus;

            Active = this;
            SetUpEventSystem();
            ApplyFocusMode();
            Changed?.Invoke();
        }

        public void UnscaledTick(float unscaledDeltaTime)
        {
            if (!_started) return;
            _rebindEnded = false;
            SetUpEventSystem();

            if (_rumblePad != null && (_rumbleLeft -= unscaledDeltaTime) <= 0f) StopRumble();

            bool lost = _padLost;
            _padLost = false;
            if (_seenDevice != Device)
            {
                Device = _seenDevice;
                if (!IsGamepad) StopRumble();
                Changed?.Invoke();
                _events.Publish(new InputDeviceChangedEvent(Device));
            }
            if (lost) _events.Publish(new GamepadLostEvent());

            var context = _settings.PopupsUseUIContext && _focus != null && _focus.HasOpenPopup ? InputContext.UI : Context;
            if (context != ActiveContext)
            {
                ActiveContext = context;
                ApplyContext();
            }
            ApplyFocusMode();

            if (!_backPressed) return;
            _backPressed = false;
            if (ActiveContext == InputContext.UI && _ui != null) GoBack();
        }

        private async void GoBack()
        {
            try { await _ui.GoBackAsync(); }
            catch (OperationCanceledException) { }
            catch (Exception ex) { _log?.Error($"Back failed: {ex}", "Input"); }
        }

        // The UI map stays on in gameplay so that HUD buttons still react to touch and mouse.
        private void ApplyContext()
        {
            foreach (var map in Actions.actionMaps)
            {
                if (map.name == "UI" || ActiveContext == InputContext.Gameplay) map.Enable();
                else map.Disable();
            }
        }

        private void ApplyFocusMode()
        {
            if (_focus == null) return;
            bool navigating = ActiveContext == InputContext.UI && (IsGamepad || (Device == InputDeviceKind.KeyboardMouse && _keyboardNavigation));
            _focus.FocusMode = navigating ? UIFocusMode.Navigation : UIFocusMode.Pointer;
        }

        // ---- Devices -------------------------------------------------------------------------------------------------

        private static InputDeviceKind GuessDevice()
        {
            if (Application.isMobilePlatform) return InputDeviceKind.Touch;
            if (Keyboard.current == null && Mouse.current == null)
            {
                foreach (var pad in Gamepad.all) // handheld PCs and TVs
                    if (!InputDevices.IsOnScreen(pad)) return InputDevices.KindOf(pad);
                if (Touchscreen.current != null) return InputDeviceKind.Touch;
            }
            return InputDeviceKind.KeyboardMouse;
        }

        private void OnInputEvent(InputEventPtr e, InputDevice device)
        {
            if (!e.IsA<StateEvent>() && !e.IsA<DeltaStateEvent>()) return;

            switch (device)
            {
                case Gamepad pad:
                    if (pad == _pad && _seenDevice >= InputDeviceKind.Gamepad) return; // a PlayStation pad sends events all the time
                    if (!InputDevices.IsActuated(e, pad)) return;
                    if (InputDevices.IsOnScreen(pad))
                    {
                        _seenDevice = InputDeviceKind.Touch;
                        return;
                    }
                    _pad = pad;
                    _seenDevice = InputDevices.KindOf(pad);
                    _mouseTravel = 0f;
                    break;

                case Touchscreen:
                    _seenDevice = InputDeviceKind.Touch;
                    _mouseTravel = 0f;
                    break;

                case Keyboard keyboard:
                    if (IsPressed(keyboard.escapeKey, e)) break; // the Back button of an Android phone
                    if (_seenDevice != InputDeviceKind.KeyboardMouse && InputDevices.IsActuated(e, device)) _seenDevice = InputDeviceKind.KeyboardMouse;
                    break;

                case Mouse mouse:
                    if (_seenDevice == InputDeviceKind.KeyboardMouse && !_keyboardNavigation) return;
                    if (mouse.delta.ReadValueFromEvent(e, out var delta)) _mouseTravel += delta.magnitude;
                    if (_mouseTravel >= MouseSwitchPixels || IsPressed(mouse.leftButton, e) || IsPressed(mouse.rightButton, e)) UsePointer();
                    break;

                case Pen pen:
                    if (IsPressed(pen.tip, e)) UsePointer();
                    break;
            }
        }

        private static bool IsPressed(UnityEngine.InputSystem.Controls.ButtonControl button, InputEventPtr e) =>
            button.ReadValueFromEvent(e, out float value) && value > 0.5f;

        private void UsePointer()
        {
            _seenDevice = InputDeviceKind.KeyboardMouse;
            _keyboardNavigation = false;
            _mouseTravel = 0f;
        }

        private void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (device != _pad || (change != InputDeviceChange.Removed && change != InputDeviceChange.Disconnected)) return;
            if (_rumblePad == _pad) _rumblePad = null; // it is gone, nothing to stop
            _pad = null;
            if (_seenDevice < InputDeviceKind.Gamepad) return; // the player had already moved to another device
            _padLost = true;
            _seenDevice = Application.isMobilePlatform ? InputDeviceKind.Touch : InputDeviceKind.KeyboardMouse;
        }

        private void OnNavigation(InputAction.CallbackContext context)
        {
            if (context.control.device is Keyboard && ActiveContext == InputContext.UI) _keyboardNavigation = true;
        }

        // Checked now, before the EventSystem handles the same press and closes the dropdown or ends the text edit.
        private void OnCancel(InputAction.CallbackContext context)
        {
            if (ActiveContext != InputContext.UI || _rebinding || _rebindEnded || (_focus != null && _focus.IsInputBlocked)) return;
            var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (selected != null && (IsTyping(selected) || IsDropdownItem(selected))) return;
            _backPressed = true;
        }

        private static bool IsTyping(GameObject selected)
        {
            if (selected.TryGetComponent<InputField>(out var field) && field.isFocused) return true;
#if GAMECORE_INPUT_TMP
            if (selected.TryGetComponent<TMPro.TMP_InputField>(out var tmp) && tmp.isFocused) return true;
#endif
            return false;
        }

        // An item of an open list handles Cancel itself and sits under the dropdown, which handles it too.
        private static bool IsDropdownItem(GameObject selected) =>
            selected.TryGetComponent<ICancelHandler>(out _) && selected.transform.parent != null
            && selected.transform.parent.GetComponentInParent<ICancelHandler>() != null;

        // ---- EventSystem ---------------------------------------------------------------------------------------------

        // Scenes bring their own EventSystem. The old input module cannot read the Input System.
        private void SetUpEventSystem()
        {
            var current = EventSystem.current;
            if (current == _eventSystem || current == null) return;
            _eventSystem = current;

            if (!current.TryGetComponent<StandaloneInputModule>(out var old) || old.GetType() != typeof(StandaloneInputModule)) return;
            old.enabled = false;
            UnityEngine.Object.Destroy(old);
            if (!current.TryGetComponent<InputSystemUIInputModule>(out _))
                current.gameObject.AddComponent<InputSystemUIInputModule>().actionsAsset = Actions;
        }

        // ---- Rumble --------------------------------------------------------------------------------------------------

        public void Rumble(float lowFrequency, float highFrequency, float seconds)
        {
            if (!RumbleEnabled || !IsGamepad || _pad == null || seconds <= 0f) return;
            if (_rumblePad != _pad) StopRumble();
            _rumblePad = _pad;
            _rumbleLeft = seconds;
            _pad.SetMotorSpeeds(Mathf.Clamp01(lowFrequency), Mathf.Clamp01(highFrequency));
        }

        private void StopRumble()
        {
            _rumblePad?.SetMotorSpeeds(0f, 0f);
            _rumblePad = null;
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) StopRumble(); // the motors keep running while the game is in the background
        }

        public void Dispose()
        {
            if (!_started) return;
            _started = false;
            StopRumble();
            InputSystem.onEvent -= OnInputEvent;
            InputSystem.onDeviceChange -= OnDeviceChange;
            Application.focusChanged -= OnApplicationFocus;
            if (_navigate != null) _navigate.performed -= OnNavigation;
            if (_submit != null) _submit.performed -= OnNavigation;
            if (_cancel != null) _cancel.performed -= OnCancel;
            _rebindOperation?.Cancel();
            if (Active == this) Active = null;
            Actions.Disable();
            _ownActions?.Dispose();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Active = null;
            Changed = null;
        }
    }
}
