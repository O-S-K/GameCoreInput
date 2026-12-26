using UnityEngine;

namespace GameCore.Inputs
{
    /// <summary>Shows objects only on some devices, e.g. the on-screen stick on touch. Put it on a parent, not on the targets.</summary>
    [AddComponentMenu("GameCore/Input Device Visibility")]
    public sealed class InputDeviceVisibility : MonoBehaviour
    {
        [SerializeField] private bool _touch = true;
        [SerializeField] private bool _keyboardMouse;
        [SerializeField] private bool _gamepad;
        [SerializeField] private GameObject[] _targets = new GameObject[0];

        public void Configure(bool touch, bool keyboardMouse, bool gamepad, params GameObject[] targets)
        {
            _touch = touch;
            _keyboardMouse = keyboardMouse;
            _gamepad = gamepad;
            _targets = targets;
            Refresh();
        }

        private void OnEnable()
        {
            InputService.Changed += Refresh;
            Refresh();
        }

        private void OnDisable() => InputService.Changed -= Refresh;

        private void Refresh()
        {
            var input = InputService.Active;
            if (input == null) return;
            bool show = input.IsGamepad ? _gamepad : input.Device == InputDeviceKind.Touch ? _touch : _keyboardMouse;
            foreach (var target in _targets)
                if (target != null) target.SetActive(show);
        }
    }
}
