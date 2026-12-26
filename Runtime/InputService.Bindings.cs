using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GameCore.Inputs
{
    public sealed partial class InputService
    {
        public const string StorageKey = "gamecore.input.bindings";

        [Serializable]
        private sealed class SavedBindings { public string Overrides; }

        private readonly List<InputControl> _promptControls = new(4);
        private InputActionRebindingExtensions.RebindingOperation _rebindOperation;
        private bool _rebinding;
        private bool _rebindEnded; // until the next tick: the Escape that cancelled it must not also go back

        public string GetPrompt(InputAction action)
        {
            string shared = CollectPromptControls(action);
            if (shared != null) return InputDevices.NameOf(Device, shared);
            if (_promptControls.Count == 0) return string.Empty;
            if (_promptControls.Count == 1) return ControlName(_promptControls[0]);

            var text = new StringBuilder();
            for (int i = 0; i < _promptControls.Count; i++)
            {
                if (i > 0) text.Append('/');
                text.Append(ControlName(_promptControls[i]));
            }
            return text.ToString();
        }

        public Sprite GetIcon(InputAction action)
        {
            if (_settings.Icons == null) return null;
            string shared = CollectPromptControls(action);
            if (shared == null && _promptControls.Count != 1) return null;
            return _settings.Icons.Find(Device, shared ?? InputDevices.PathOnDevice(_promptControls[0]));
        }

        // Keyboards name their keys themselves, so an AZERTY player sees Z where a QWERTY player sees W.
        private string ControlName(InputControl control) =>
            IsGamepad ? InputDevices.NameOf(Device, InputDevices.PathOnDevice(control)) : control.displayName;

        public int FindBinding(InputAction action)
        {
            foreach (var control in action.controls)
                if (IsOnCurrentDevice(control.device)) return action.GetBindingIndexForControl(control);
            return -1;
        }

        /// <summary>
        /// Fills _promptControls with the control(s) of the first binding for the current device. Returns the parent control
        /// ("leftStick", "dpad") when a composite uses all four directions of one.
        /// </summary>
        private string CollectPromptControls(InputAction action)
        {
            _promptControls.Clear();
            if (action == null) return null;
            int index = FindBinding(action);
            if (index < 0) return null;

            int first = index, last = index;
            if (action.bindings[index].isPartOfComposite)
            {
                while (first > 0 && action.bindings[first - 1].isPartOfComposite) first--;
                while (last + 1 < action.bindings.Count && action.bindings[last + 1].isPartOfComposite) last++;
            }

            string part = null;
            foreach (var control in action.controls)
            {
                if (!IsOnCurrentDevice(control.device)) continue;
                int binding = action.GetBindingIndexForControl(control);
                if (binding < first || binding > last) continue;
                string name = action.bindings[binding].name;
                if (_promptControls.Count > 0 && name == part) continue; // "W" is enough, without "Up Arrow"
                part = name;
                _promptControls.Add(control);
            }

            if (_promptControls.Count < 2 || !IsGamepad) return null;
            var parent = _promptControls[0].parent;
            for (int i = 1; i < _promptControls.Count; i++)
                if (_promptControls[i].parent != parent) return null;
            return parent is InputDevice ? null : InputDevices.PathOnDevice(parent);
        }

        private bool IsOnCurrentDevice(InputDevice device) =>
            IsGamepad ? device is Gamepad && (_pad == null ? !InputDevices.IsOnScreen(device) : device == _pad)
            : Device == InputDeviceKind.KeyboardMouse && device is Keyboard or Mouse;

        public async UniTask<InputRebindResult> RebindAsync(InputAction action, int bindingIndex = -1, CancellationToken ct = default)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            if (_rebinding || ct.IsCancellationRequested) return new InputRebindResult(InputRebindStatus.Cancelled);
            if (bindingIndex < 0) bindingIndex = FindBinding(action);
            if (bindingIndex < 0) return new InputRebindResult(InputRebindStatus.Unavailable);

            string previous = action.bindings[bindingIndex].overridePath;
            bool wasEnabled = action.enabled;
            bool completed;
            _rebinding = true;
            action.Disable(); // the Input System refuses to rebind an enabled action
            try
            {
                var done = new UniTaskCompletionSource<bool>();
                _rebindOperation = action.PerformInteractiveRebinding(bindingIndex)
                    .WithCancelingThrough("<Keyboard>/escape")
                    .WithTimeout(_settings.RebindTimeoutSeconds)
                    .WithMatchingEventsBeingSuppressed() // or the new button would also click the focused menu item
                    .OnComplete(_ => done.TrySetResult(true))
                    .OnCancel(_ => done.TrySetResult(false));
                if (IsGamepad) _rebindOperation.WithControlsHavingToMatchPath("<Gamepad>");
                else _rebindOperation.WithControlsHavingToMatchPath("<Keyboard>").WithControlsHavingToMatchPath("<Mouse>");
                _rebindOperation.Start();

                using (ct.Register(_rebindOperation.Cancel)) completed = await done.Task;
            }
            finally
            {
                _rebindOperation?.Dispose();
                _rebindOperation = null;
                _rebinding = false;
                _rebindEnded = true;
                if (wasEnabled && _started) action.Enable();
            }
            if (!completed) return new InputRebindResult(InputRebindStatus.Cancelled);

            var conflict = FindConflict(action, bindingIndex);
            if (conflict != null)
            {
                if (previous == null) action.RemoveBindingOverride(bindingIndex);
                else action.ApplyBindingOverride(bindingIndex, previous);
                return new InputRebindResult(InputRebindStatus.Conflict, conflict);
            }

            SaveBindings();
            return new InputRebindResult(InputRebindStatus.Completed);
        }

        private static InputAction FindConflict(InputAction action, int bindingIndex)
        {
            string path = action.bindings[bindingIndex].effectivePath;
            foreach (var other in action.actionMap.actions)
            {
                for (int i = 0; i < other.bindings.Count; i++)
                {
                    if (other == action && i == bindingIndex) continue;
                    if (!other.bindings[i].isComposite && string.Equals(other.bindings[i].effectivePath, path, StringComparison.OrdinalIgnoreCase))
                        return other;
                }
            }
            return null;
        }

        public void ResetBindings()
        {
            Actions.RemoveAllBindingOverrides();
            SaveBindings();
        }

        private void SaveBindings()
        {
            _storage?.Save(StorageKey, new SavedBindings { Overrides = Actions.SaveBindingOverridesAsJson() });
            Changed?.Invoke();
        }

        private void LoadBindings()
        {
            Actions.RemoveAllBindingOverrides(); // in the Editor the asset keeps the overrides of the last session
            if (_storage == null || !_storage.TryLoad(StorageKey, out SavedBindings saved) || string.IsNullOrEmpty(saved?.Overrides)) return;
            try { Actions.LoadBindingOverridesFromJson(saved.Overrides); }
            catch (Exception ex) { _log?.Warn($"Saved key bindings were ignored: {ex.Message}", "Input"); }
        }
    }
}
