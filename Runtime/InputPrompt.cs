using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace GameCore.Inputs
{
    /// <summary>
    /// Shows the button for an action on the device in use, and follows device changes and rebinding.
    /// The icon is used when the icon set has one; otherwise the name goes to <c>On Text</c> (bind it to a text's "text").
    /// </summary>
    [AddComponentMenu("GameCore/Input Prompt")]
    public sealed class InputPrompt : MonoBehaviour
    {
        [Serializable] public sealed class TextEvent : UnityEvent<string> { }

        [Tooltip("Map/Action, e.g. Player/Jump.")]
        [SerializeField] private string _action = "UI/Submit";
        [SerializeField] private Image _icon;
        [SerializeField] private TextEvent _onText = new();

        public string Action
        {
            get => _action;
            set { _action = value; Refresh(); }
        }

        public TextEvent OnText => _onText;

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
            InputAction action = input.Actions.FindAction(_action);
            Sprite icon = action != null && _icon != null ? input.GetIcon(action) : null;
            if (_icon != null)
            {
                _icon.enabled = icon != null;
                _icon.sprite = icon;
            }
            _onText.Invoke(icon != null ? string.Empty : input.GetPrompt(action));
        }
    }
}
